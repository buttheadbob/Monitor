#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sandbox.Game.Entities;
using SenX.Monitor.Magnetar.Hooks;
using SenX.Monitor.Magnetar.Patching;
using VRage.Game.Entity;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>The hooks for calls the cluster plugin has put its own method in place of.</summary>
public sealed class StandInTests
{
    private static readonly List<string> s_ran = [];

    private static void First(string value) => s_ran.Add("first " + value);

    private static void Second(string value) => s_ran.Add("second " + value);

    private static void OtherShape(int value) => s_ran.Add("shape");

    private static void Entity(MyEntity entity)
    {
        // Only its shape is looked at.
    }

    private static void Parallel(IMyParallelUpdateable entity)
    {
        // Only its shape is looked at.
    }

    private static MethodInfo Method(string name) => typeof(StandInTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    [Fact]
    public void A_hook_runs_the_games_call_until_a_plugin_has_its_own_and_then_keeps_to_that_one()
    {
        s_ran.Clear();
        var call = new StandInCall<string>(value => s_ran.Add("game " + value));
        call.Run("a");

        Assert.False(call.Use(Method(nameof(OtherShape))));
        Assert.True(call.Use(Method(nameof(First))));
        call.Run("b");

        // Code that calls the first can still be running.
        Assert.False(call.Use(Method(nameof(Second))));
        Assert.True(call.Use(Method(nameof(First))));
        call.Run("c");

        Assert.Equal(["game a", "first b", "first c"], s_ran);
    }

    [Fact]
    public void Every_entity_update_the_cluster_plugin_can_take_over_has_a_hook_that_fits()
    {
        CallTarget[] targets = [.. TargetTable.Build().SelectMany(caller => caller.Targets).Where(target => target.StandIn != null)];
        Assert.NotEmpty(targets);

        foreach (CallTarget target in targets)
        {
            bool parallel = target.Type.EndsWith(nameof(IMyParallelUpdateable), StringComparison.Ordinal);
            MethodInfo plugin = Method(parallel ? nameof(Parallel) : nameof(Entity));
            MethodInfo? hook = target.StandIn!(plugin);

            Assert.True(hook != null && CallMatch.Fits(hook, plugin), target.Type + "." + target.Method + " has no hook for a stand-in.");
            Assert.NotEqual(target.Hook, hook);
        }
    }
}
