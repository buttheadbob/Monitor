#nullable enable
using System;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.World;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>When a cluster node counts as having nothing to run.</summary>
public sealed class ClusterFaultTests : IDisposable
{
    private sealed class FakeOwner : ICensusOwner
    {
        public bool Nothing { get; set; }

        public void Begin()
        {
        }

        public bool Owns(long entityId) => true;

        public bool HasPlayer(ulong steamId) => true;

        public CensusOwnership End(out bool playersKnown, out int? partitions)
        {
            playersKnown = true;
            partitions = null;
            return CensusOwnership.Known;
        }

        public bool RunsNothing() => Nothing;
    }

    private readonly FakeOwner _cluster = new();
    private long _now = Clock.Now();

    public ClusterFaultTests()
    {
        MonitorCore.Initialize();
        FrameEngine.Idle = false;
    }

    public void Dispose() => FrameEngine.Idle = false;

    private static void Counted(uint grids, uint players, CensusOwnership ownership = CensusOwnership.Known)
    {
        ref CensusRecord row = ref Census.Rows.Reserve();
        row = new CensusRecord { Grids = grids, OnlinePlayers = players, Ownership = (uint)ownership };
        Census.Rows.Commit();
    }

    private bool Idle(IdleNode node)
    {
        _now += Clock.Frequency * 2L;
        node.Check(_now);
        return FrameEngine.Idle;
    }

    [Fact]
    public void A_node_is_idle_only_when_nothing_of_its_own_is_here_either()
    {
        _cluster.Nothing = true;
        var node = new IdleNode(_cluster);

        Counted(4U, 0U);
        Assert.False(Idle(node));

        Counted(0U, 1U);
        Assert.False(Idle(node));

        Counted(0U, 0U, CensusOwnership.Unknown);
        Assert.False(Idle(node));

        Counted(0U, 0U);
        Assert.True(Idle(node));

        _cluster.Nothing = false;
        Assert.False(Idle(node));
    }

    [Fact]
    public void Players_who_may_be_on_another_node_dont_keep_it_from_being_idle()
    {
        _cluster.Nothing = true;
        var node = new IdleNode(_cluster);

        ref CensusRecord row = ref Census.Rows.Reserve();
        row = new CensusRecord { OnlinePlayers = 12U, PlayersElsewhere = Census.PlayersUnknown, Ownership = (uint)CensusOwnership.Known };
        Census.Rows.Commit();

        Assert.True(Idle(node));
    }

    [Fact]
    public void One_pass_that_couldnt_ask_leaves_an_idle_node_idle_and_a_census_that_stopped_doesnt()
    {
        _cluster.Nothing = true;
        var node = new IdleNode(_cluster);

        // More passes that found something than are asked for again at once.
        for (int i = 0; i < 8; i++)
        {
            Counted(4U, 0U);
            Assert.False(Idle(node));
        }

        Counted(0U, 0U);
        Assert.True(Idle(node));

        Counted(9U, 0U, CensusOwnership.Unknown);
        Assert.True(Idle(node));

        // Nothing has been counted for minutes, so the cluster's word is all there is.
        _now += Clock.Frequency * 180L;
        Assert.False(Idle(node));
    }
}
