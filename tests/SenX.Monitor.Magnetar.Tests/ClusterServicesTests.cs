#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using PluginSdk.Clustering;
using PluginSdk.Commands;
using SenX.Monitor.Api;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Reporting;
using SenX.Monitor.Magnetar.World;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>
/// PluginSdk's cluster services as Monitor finds them by name: against the real ones, and against ones with something gone,
/// where only what needs it may be lost.
/// </summary>
public sealed class ClusterServicesTests : IDisposable
{
    private sealed class FakeProvider : IPluginClusterProvider, IPluginClusterViewProvider
    {
        public NodeContext Context { get; } = new() { Available = true, Node = "a", Role = "Regular", OwnedPartitions = { [1UL] = 1L, [2UL] = 1L } };

        public Dictionary<long, PluginEntityResidence> Entities { get; } = [];

        public Dictionary<string, Func<PluginMessage, Task<byte[]>>> Handlers { get; } = new(StringComparer.Ordinal);

        public Exception? RegisterFails { get; set; }

        public string? WontLeave { get; set; }

        public event Action? ContextChanged
        {
            add
            {
                // Monitor asks every frame and listens to nothing.
            }

            remove
            {
                // As above.
            }
        }

        public Task<PluginResult> ExecuteAsync(PluginRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PluginResult> RequestAsync(string plugin, PluginTarget target, string topic, byte[] payload, Guid operationId, TimeSpan timeout, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public IDisposable RegisterHandler(string plugin, string topic, Func<PluginMessage, Task<byte[]>> handler)
        {
            if (RegisterFails != null)
                throw RegisterFails;

            Handlers.Add(topic, handler);
            return new Registration(this, topic);
        }

        public IReadOnlyList<PluginPlayerInfo> OnlinePlayers() => [new() { SteamId = 1UL, Node = "a" }, new() { SteamId = 2UL, Node = "b" }];

        public IReadOnlyList<PluginPlayerPosition> PlayerPositions() => [];

        public PluginEntityPlacement? LocateEntity(long entityId) =>
            Entities.TryGetValue(entityId, out PluginEntityResidence residence) ? new PluginEntityPlacement { EntityId = entityId, Residence = residence } : null;

        private void Leave(string topic)
        {
            if (topic == WontLeave)
                throw new InvalidOperationException("Not now.");

            Handlers.Remove(topic);
        }

        private sealed class Registration(FakeProvider provider, string topic) : IDisposable
        {
            public void Dispose() => provider.Leave(topic);
        }
    }

    /// <summary>A type that has kept its name and lost its members.</summary>
    public static class Emptied;

    // How Magnetar knows a process is a cluster's node.
    private const string NodeVariable = "CLUSTER_NODE_ID";

    private readonly FakeProvider _provider = new();

    public ClusterServicesTests()
    {
        MonitorCore.Initialize();
        Environment.SetEnvironmentVariable(NodeVariable, "a");
        PluginCluster.BindOwner(MonitorTopics.PluginId, typeof(ClusterServices).Assembly);
        Assert.True(PluginCluster.Register(_provider));
    }

    public void Dispose()
    {
        PluginCluster.Unregister(_provider);
        Environment.SetEnvironmentVariable(NodeVariable, null);
        CensusWalker.OwnedBy(null);
        FrameEngine.Idle = false;
    }

    private static Type? Sdk(string name) => typeof(ServerCommands).Assembly.GetType("PluginSdk.Clustering." + name);

    // Magnetar's own ForPlugin knows a plugin by the assembly that calls, which for this one has to be Monitor's.
    private static object Client() => new ClusterServices().ForPlugin(MonitorTopics.PluginId)!;

    private static ClusterServices Changed(string name, Type? type) => new(asked => asked == name ? type : Sdk(asked));

    [Fact]
    public void Magnetar_knows_monitor_by_its_own_assembly()
    {
        var client = Assert.IsType<PluginClusterClient>(Client());
        Assert.Equal(MonitorTopics.PluginId, client.PluginId);
        Assert.Throws<InvalidOperationException>(() => new ClusterServices().ForPlugin("someone-else"));
    }

    [Fact]
    public void A_node_is_read_as_the_cluster_has_it()
    {
        var services = new ClusterServices();

        Assert.Same(_provider, services.Current());
        Assert.True(services.Available(_provider));
        Assert.Equal(new NodeState("a", "Regular", true, 2), services.Node());
        Assert.True(services.InCluster);

        PluginCluster.Unregister(_provider);
        Assert.Null(services.Current());
        Assert.Null(services.Node());
    }

    [Theory]
    [InlineData(PluginEntityResidence.Local, true)]
    [InlineData(PluginEntityResidence.Frozen, true)]
    [InlineData(PluginEntityResidence.Unowned, false)]
    [InlineData(PluginEntityResidence.Absent, false)]
    public void Only_what_the_node_owns_is_its_own(PluginEntityResidence residence, bool own)
    {
        _provider.Entities[7L] = residence;
        Func<long, bool?> owns = new ClusterServices().Ownership(Client());

        Assert.Equal(own, owns(7L));
        Assert.Null(owns(8L));
    }

    [Fact]
    public void Players_on_other_nodes_are_told_apart()
    {
        var elsewhere = new HashSet<ulong>();

        Assert.True(new ClusterServices().PlayersElsewhere(Client())("a", elsewhere));
        Assert.Equal([2UL], elsewhere);
    }

    [Fact]
    public async Task A_topic_gets_what_the_message_carries()
    {
        IDisposable topic = new ClusterServices().Register(_provider, MonitorTopics.PluginId, "t", payload => Task.FromResult<byte[]>([(byte)(payload![0] + 1)]));

        Assert.Equal([5], await _provider.Handlers["t"](new PluginMessage { Payload = [4] }));

        topic.Dispose();
        Assert.Empty(_provider.Handlers);
    }

    [Fact]
    public void A_topic_that_wont_go_keeps_none_of_the_others()
    {
        using var messages = new MessageApi(static () => null, new ClusterServices());
        messages.Register(_provider, MonitorTopics.PluginId);

        // Neither the first nor the last to go.
        _provider.WontLeave = _provider.Handlers.Keys.ElementAt(1);
        Assert.Throws<InvalidOperationException>(messages.Dispose);
        Assert.Equal(_provider.WontLeave, Assert.Single(_provider.Handlers.Keys));
    }

    [Fact]
    public void What_the_provider_throws_comes_out_as_it_was()
    {
        _provider.RegisterFails = new InvalidOperationException("Taken.");
        Assert.Throws<InvalidOperationException>(() =>
        {
            using IDisposable topic = new ClusterServices().Register(_provider, MonitorTopics.PluginId, "t", _ => Task.FromResult<byte[]>([]));
        });
    }

    // Each name Monitor uses, gone or emptied. The census must carry on, and the message topics must stay on unless it's theirs.
    [Theory]
    [InlineData("PluginEntityPlacement", true, CensusOwnership.Unknown, true, false)]
    [InlineData("PluginEntityResidence", true, CensusOwnership.Unknown, true, false)]
    [InlineData("PluginPlayerInfo", true, CensusOwnership.Known, false, true)]
    [InlineData("PluginMessage", false, CensusOwnership.Known, true, true)]
    [InlineData("PluginClusterClient", true, CensusOwnership.Unknown, false, false)]
    [InlineData("NodeContext", false, CensusOwnership.Unknown, false, false)]
    [InlineData("IPluginClusterProvider", false, CensusOwnership.Unknown, false, false)]
    public void Something_gone_from_the_cluster_services_costs_only_what_needs_it(string gone, bool topics, CensusOwnership ownership, bool players, bool idle)
    {
        _provider.Entities[7L] = PluginEntityResidence.Local;
        _provider.Context.OwnedPartitions.Clear();

        foreach (Type? type in new[] { null, typeof(Emptied) })
        {
            using (var services = new MagnetarServices(Changed(gone, type)))
            {
                services.Step();
                Assert.Equal(topics, _provider.Handlers.Count > 0);

                ClusterCensusOwner owner = Assert.IsType<ClusterCensusOwner>(CensusWalker.Owner);
                owner.Begin();
                Assert.True(owner.Owns(7L));
                owner.HasPlayer(2UL);
                Assert.Equal(ownership, owner.End(out bool playersKnown, out _));
                Assert.Equal(players, playersKnown);
                Assert.Equal(idle, owner.RunsNothing());
            }

            Assert.Empty(_provider.Handlers);
            Assert.Null(CensusWalker.Owner);
        }
    }

    // Magnetar listens to every exception in the process, and stops a plugin whose own code throws one of these, even when
    // the plugin catches it. This is the same test Magnetar makes.
    [Theory]
    [InlineData("PluginEntityPlacement")]
    [InlineData("PluginEntityResidence")]
    [InlineData("PluginPlayerInfo")]
    [InlineData("PluginMessage")]
    [InlineData("PluginClusterClient")]
    [InlineData("NodeContext")]
    [InlineData("IPluginClusterProvider")]
    [InlineData("PluginCluster")]
    public void Something_gone_never_makes_magnetar_stop_all_of_monitor(string gone)
    {
        var stops = new List<string>();
        int thread = Environment.CurrentManagedThreadId;

        void Listen(object? sender, FirstChanceExceptionEventArgs thrown)
        {
            if (Environment.CurrentManagedThreadId == thread
                && (thrown.Exception as MemberAccessException ?? thrown.Exception.InnerException as MemberAccessException) is { } broken
                && broken.TargetSite?.DeclaringType?.Assembly == typeof(ClusterServices).Assembly)
            {
                stops.Add(broken.Message);
            }
        }

        _provider.Entities[7L] = PluginEntityResidence.Local;
        AppDomain.CurrentDomain.FirstChanceException += Listen;

        try
        {
            foreach (Type? type in new[] { null, typeof(Emptied) })
            {
                using var services = new MagnetarServices(Changed(gone, type));
                services.Step();

                if (CensusWalker.Owner is ClusterCensusOwner owner)
                {
                    owner.Begin();
                    owner.Owns(7L);
                    owner.HasPlayer(2UL);
                    owner.End(out _, out _);
                    owner.RunsNothing();
                }
            }
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Listen;
        }

        Assert.Empty(stops);
    }

    private interface IProviderWithAnother
    {
        IDisposable RegisterHandler(string topic);

        IDisposable RegisterHandler(string plugin, string topic, Func<object, Task<byte[]>> handler);
    }

    private sealed class ProviderWithAnother : IProviderWithAnother, IDisposable
    {
        public string? Registered { get; private set; }

        public IDisposable RegisterHandler(string topic) => throw new InvalidOperationException("The wrong one.");

        public IDisposable RegisterHandler(string plugin, string topic, Func<object, Task<byte[]>> handler)
        {
            Registered = topic;
            return this;
        }

        public void Dispose() => Registered = null;
    }

    [Fact]
    public void Another_way_to_register_beside_the_known_one_costs_nothing()
    {
        using var provider = new ProviderWithAnother();
        using IDisposable topic = Changed("IPluginClusterProvider", typeof(IProviderWithAnother)).Register(provider, MonitorTopics.PluginId, "t", _ => Task.FromResult<byte[]>([]));

        Assert.Equal("t", provider.Registered);
    }

    [Fact]
    public void Without_the_front_door_nothing_is_thrown_at_the_plugin()
    {
        foreach (Type? type in new[] { null, typeof(Emptied) })
        {
            using var services = new MagnetarServices(Changed("PluginCluster", type));
            services.Step();
            Assert.Null(CensusWalker.Owner);
        }
    }

    [Fact]
    public void Nothing_of_monitors_names_the_cluster_services_in_code()
    {
        // Magnetar compiles Monitor against its own PluginSdk, so one name that's gone there would stop all of it. The
        // assembly lists every outside type its code uses, inside methods too.
        using FileStream stored = File.OpenRead(typeof(ClusterServices).Assembly.Location);
        using var file = new PEReader(stored);
        MetadataReader names = file.GetMetadataReader();
        string[] used = names.TypeReferences.Select(names.GetTypeReference).Select(type => names.GetString(type.Namespace) + "." + names.GetString(type.Name)).ToArray();

        Assert.Contains("PluginSdk.Commands.ServerCommands", used, StringComparer.Ordinal);
        Assert.DoesNotContain(used, name => name.StartsWith("PluginSdk.Clustering.", StringComparison.Ordinal));
    }
}
