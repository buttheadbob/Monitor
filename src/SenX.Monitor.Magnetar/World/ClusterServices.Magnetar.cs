#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using PluginSdk.Commands;

namespace SenX.Monitor.Magnetar.World;

/// <summary>What a cluster says about this node. <see cref="Parts"/> is null when it doesn't say how many it runs.</summary>
internal record struct NodeState(string? Node, string? Role, bool Available, int? Parts);

/// <summary>
/// PluginSdk's cluster and message services, found by name. They still change between releases, and Magnetar compiles
/// Monitor from source against its own PluginSdk, so one name in the code that's gone there would cost all of Monitor.
/// Found this way it costs only what asks for it: each call throws <see cref="NotSupportedException"/> on its own. Never
/// a <see cref="MissingMemberException"/>, however well it fits: Magnetar takes one from a plugin's own code, caught or
/// not, to mean the whole plugin is broken, and stops it.
/// </summary>
internal sealed class ClusterServices
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

    private readonly Func<string, Type?> _find;
    private readonly Lazy<Func<bool>> _inCluster;
    private readonly Lazy<Func<string, object?>> _forPlugin;
    private readonly Lazy<Func<object?>> _current;
    private readonly Lazy<Func<object, object?>> _context;
    private readonly Lazy<Func<object, bool>> _available;
    private readonly Lazy<Func<object, string?>> _node;
    private readonly Lazy<Func<object, string?>> _role;
    private readonly Lazy<Func<object, object?>> _parts;
    private readonly Lazy<Func<object, string?>> _playerNode;
    private readonly Lazy<Func<object, ulong>> _playerId;
    private readonly Lazy<Func<object, int>> _residence;
    private readonly Lazy<HashSet<int>> _own;
    private readonly Lazy<Func<object, byte[]?>> _payload;
    private readonly Lazy<MethodInfo> _register;

    public ClusterServices()
        : this(static name => typeof(ServerCommands).Assembly.GetType("PluginSdk.Clustering." + name))
    {
    }

    /// <summary>With types from somewhere else, for a test of a PluginSdk that has changed.</summary>
    internal ClusterServices(Func<string, Type?> find)
    {
        _find = find;
        _inCluster = new(() => Bind<Func<bool>>("PluginCluster", "get_IsClusterProcess", null));
        _forPlugin = new(() => Bind<Func<string, object?>>("PluginCluster", "ForPlugin", null, typeof(string)));
        _current = new(() => Bind<Func<object?>>("PluginCluster", "get_Current", null));
        _context = new(() => Reader<object?>("IPluginClusterProvider", "Context"));
        _available = new(() => Reader<bool>("NodeContext", "Available"));
        _node = new(() => Reader<string?>("NodeContext", "Node"));
        _role = new(() => Reader<string?>("NodeContext", "Role"));
        _parts = new(() => Reader<object?>("NodeContext", "OwnedPartitions"));
        _playerNode = new(() => Reader<string?>("PluginPlayerInfo", "Node"));
        _playerId = new(() => Reader<ulong>("PluginPlayerInfo", "SteamId"));
        _residence = new(() => Reader<int>("PluginEntityPlacement", "Residence"));
        _own = new(OwnResidences);
        _payload = new(() => Reader<byte[]?>("PluginMessage", "Payload"));
        _register = new(FindRegister);
    }

    /// <summary>True in a process that is a node of a cluster.</summary>
    public bool InCluster => _inCluster.Value();

    /// <summary>
    /// The services as the plugin with this id, which has to be the one Magnetar loaded Monitor with. PluginSdk looks at
    /// which assembly calls, so this is a delegate straight to its method: through reflection the caller would be another.
    /// </summary>
    // Unoptimized, or it can end in a jump that leaves whoever called this as the caller.
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    public object? ForPlugin(string id) => _forPlugin.Value(id);

    /// <summary>What answers now, or null before it has started. Cheap enough for every frame.</summary>
    public object? Current() => _current.Value();

    /// <summary>True once <paramref name="provider"/> takes messages.</summary>
    public bool Available(object provider) => _context.Value(provider) is { } context && _available.Value(context);

    /// <summary>What the cluster says about this node now, or null when nothing answers.</summary>
    public NodeState? Node()
    {
        if (Current() is not { } provider || _context.Value(provider) is not { } context)
            return null;

        return new NodeState(_node.Value(context), _role.Value(context), _available.Value(context), PartsOf(context));
    }

    // Only the number is lost when it's gone, so it isn't allowed to take the rest with it.
    private int? PartsOf(object context)
    {
        try
        {
            return (_parts.Value(context) as ICollection)?.Count;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Asks whether an entity is this node's own. The answer is null when the cluster can't say.</summary>
    public Func<long, bool?> Ownership(object client)
    {
        var locate = Bind<Func<long, object?>>("PluginClusterClient", "LocateEntity", client, typeof(long));
        Func<object, int> residence = _residence.Value;
        HashSet<int> own = _own.Value;
        return id => locate(id) is { } placement ? own.Contains(residence(placement)) : null;
    }

    /// <summary>
    /// Adds the players who are on another node than <paramref name="node"/>. The answer is false when the cluster can't say.
    /// </summary>
    public Func<string, HashSet<ulong>, bool> PlayersElsewhere(object client)
    {
        var online = Bind<Func<IEnumerable?>>("PluginClusterClient", "OnlinePlayers", client);
        Func<object, string?> nodeOf = _playerNode.Value;
        Func<object, ulong> idOf = _playerId.Value;

        return (node, elsewhere) =>
        {
            if (online() is not { } players)
                return false;

            foreach (object player in players)
            {
                if (!string.Equals(nodeOf(player), node, StringComparison.Ordinal))
                    elsewhere.Add(idOf(player));
            }

            return true;
        };
    }

    /// <summary>Puts <paramref name="answer"/> on a topic. It's given what each message carries.</summary>
    public IDisposable Register(object provider, string pluginId, string topic, Func<byte[]?, Task<byte[]>> answer)
    {
        Func<object, byte[]?> payload = _payload.Value;

        // Something that takes any object also takes a message, so this goes in as it is.
        Func<object, Task<byte[]>> handler = message => answer(payload(message));

        try
        {
            return _register.Value.Invoke(provider, [pluginId, topic, handler]) as IDisposable ?? throw Missing("IPluginClusterProvider", "RegisterHandler");
        }
        catch (TargetInvocationException exception) when (exception.InnerException != null)
        {
            // What it threw itself is what the caller knows how to answer.
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    private MethodInfo FindRegister()
    {
        // Each one is looked at, so another of the same name beside it takes nothing away.
        return Array.Find(TypeOf("IPluginClusterProvider").GetMethods(Any), TakesTopics) ?? throw Missing("IPluginClusterProvider", "RegisterHandler");
    }

    private static bool TakesTopics(MethodInfo method)
    {
        ParameterInfo[] parameters = method.GetParameters();

        return method.Name == "RegisterHandler"
            && parameters.Length == 3
            && parameters[0].ParameterType == typeof(string)
            && parameters[1].ParameterType == typeof(string)
            && parameters[2].ParameterType.IsAssignableFrom(typeof(Func<object, Task<byte[]>>))
            && typeof(IDisposable).IsAssignableFrom(method.ReturnType);
    }

    // Frozen is this node's too, while it's being handed over.
    private HashSet<int> OwnResidences()
    {
        Type type = TypeOf("PluginEntityResidence");
        var own = new HashSet<int>();

        foreach (string name in new[] { "Local", "Frozen" })
        {
            if (type.IsEnum && Enum.IsDefined(type, name))
                own.Add(Convert.ToInt32(Enum.Parse(type, name), System.Globalization.CultureInfo.InvariantCulture));
        }

        return own.Count > 0 ? own : throw Missing("PluginEntityResidence", "Local");
    }

    private Type TypeOf(string name) => _find(name) ?? throw new NotSupportedException("PluginSdk has no " + name + ".");

    private static NotSupportedException Missing(string type, string member) =>
        new("PluginSdk's " + type + " has no " + member + " that Monitor knows.");

    private T Bind<T>(string type, string method, object? target, params Type[] parameters) where T : Delegate
    {
        MethodInfo? found = TypeOf(type).GetMethod(method, Any, null, parameters, null);

        return found != null && found.IsStatic == (target == null) && Delegate.CreateDelegate(typeof(T), target, found, throwOnBindFailure: false) is T bound
            ? bound
            : throw Missing(type, method);
    }

    // Compiled, because the census reads one for every grid of every pass.
    private Func<object, T> Reader<T>(string type, string property)
    {
        Type owner = TypeOf(type);
        PropertyInfo found = owner.GetProperty(property, Any) ?? throw Missing(type, property);
        ParameterExpression instance = Expression.Parameter(typeof(object));

        try
        {
            return Expression.Lambda<Func<object, T>>(Expression.Convert(Expression.Property(Expression.Convert(instance, owner), found), typeof(T)), instance).Compile();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            // It's there, and isn't what it was.
            throw Missing(type, property);
        }
    }
}
