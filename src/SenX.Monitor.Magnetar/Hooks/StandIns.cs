#nullable enable
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sandbox.Game.Entities;
using VRage.Game.Entity;

namespace SenX.Monitor.Magnetar.Hooks;

/// <summary>
/// The method another plugin put in place of a call. Each kind of call has its own, set while the game's method is being
/// rewritten and before the new code can run. Until then it's the game's own call.
/// </summary>
internal sealed class StandInCall<TArgument>(Action<TArgument> game) where TArgument : class
{
    private MethodInfo? _plugin;

    public Action<TArgument> Run { get; private set; } = game;

    /// <summary>
    /// Takes a plugin's method. False when it's a different one from before: code that calls the first can still be running,
    /// and two in one method can't share a hook.
    /// </summary>
    public bool Use(MethodInfo plugin)
    {
        if (_plugin != null)
            return _plugin == plugin;

        if (Delegate.CreateDelegate(typeof(Action<TArgument>), plugin, throwOnBindFailure: false) is not Action<TArgument> call)
            return false;

        Run = call;
        _plugin = plugin;
        return true;
    }
}

/// <summary>A call that can go to another plugin's method.</summary>
internal interface IStandIn
{
    /// <inheritdoc cref="StandInCall{TArgument}.Use"/>
    bool Use(MethodInfo plugin);
}

/// <summary>An entity update that goes through another plugin's stand-in, timed as the update it stands for.</summary>
public readonly struct EntityStandIn<T> : IEntityCall, IStandIn where T : struct, IEntityCall
{
    private static readonly StandInCall<MyEntity> s_call = new(static entity => default(T).Invoke(entity));

    public int Site => default(T).Site;

    public int Phase => default(T).Phase;

    bool IStandIn.Use(MethodInfo plugin) => s_call.Use(plugin);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Invoke(MyEntity entity) => s_call.Run(entity);
}

/// <summary>The same for a parallel update, which runs on worker threads.</summary>
public readonly struct ParallelStandIn<T> : IParallelCall, IStandIn where T : struct, IParallelCall
{
    private static readonly StandInCall<IMyParallelUpdateable> s_call = new(static entity => default(T).Invoke(entity));

    public int Site => default(T).Site;

    public int Phase => default(T).Phase;

    bool IStandIn.Use(MethodInfo plugin) => s_call.Use(plugin);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Invoke(IMyParallelUpdateable entity) => s_call.Run(entity);
}
