using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SenX.Monitor.Magnetar.Patching;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

public static class OwnerTarget
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Step() => 1;

    public static IEnumerable<CodeInstruction> Keep(IEnumerable<CodeInstruction> instructions) => instructions;
}

// A run refuses to time the cluster turn when another plugin changes the physics step. Monitor's own audit and drill-down
// patches sit on those methods too while they run, and they are not another plugin.
public sealed class OwnerWhoCouldChangeTests : IDisposable
{
    private static readonly MethodInfo s_step = typeof(OwnerTarget).GetMethod(nameof(OwnerTarget.Step))!;
    private static readonly HarmonyMethod s_transpiler = new(typeof(OwnerTarget), nameof(OwnerTarget.Keep));

    private readonly List<string> _owners = new();

    public void Dispose()
    {
        foreach (string owner in _owners)
            new Harmony(owner).Unpatch(s_step, HarmonyPatchType.All, owner);
    }

    private void Patch(string owner)
    {
        _owners.Add(owner);
        new Harmony(owner).Patch(s_step, transpiler: s_transpiler);
    }

    [Theory]
    [InlineData("own")]
    [InlineData("audit")]
    [InlineData("drill")]
    public void Monitors_own_patches_are_not_named_as_another_plugin(string which)
    {
        Patch(which switch
        {
            "own" => PatchEngine.OwnHarmonyId,
            "audit" => PatchAudit.HarmonyId,
            _ => DrillDown.HarmonyId,
        });

        Assert.Null(PatchEngine.OwnerWhoCouldChange(Harmony.GetPatchInfo(s_step)));
    }

    [Fact]
    public void Another_plugins_transpiler_is_named()
    {
        Patch(DrillDown.HarmonyId);
        Patch("another.plugin");

        Assert.Equal("another.plugin", PatchEngine.OwnerWhoCouldChange(Harmony.GetPatchInfo(s_step)));
    }
}
