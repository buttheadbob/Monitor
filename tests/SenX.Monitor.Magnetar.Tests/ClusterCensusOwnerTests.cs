#nullable enable
using System;
using System.Collections.Generic;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.World;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>Which grids and players a cluster node counts as its own, from what Magnetar's cluster services say.</summary>
public sealed class ClusterCensusOwnerTests
{
    private readonly Dictionary<long, bool> _entities = [];
    private readonly Dictionary<ulong, string> _players = [];
    private NodeState _node = new("a", "Regular", true, 2);
    private int _playerReads;

    private ClusterCensusOwner Owner() => new(id => _entities.TryGetValue(id, out bool own) ? own : null, PlayersElsewhere, () => _node);

    private bool PlayersElsewhere(string node, HashSet<ulong> elsewhere)
    {
        _playerReads++;

        foreach (KeyValuePair<ulong, string> player in _players)
        {
            if (player.Value != node)
                elsewhere.Add(player.Key);
        }

        return true;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_what_the_node_owns_is_its_own(bool own)
    {
        _entities[7L] = own;
        ClusterCensusOwner owner = Owner();
        owner.Begin();

        Assert.Equal(own, owner.Owns(7L));
        Assert.Equal(CensusOwnership.Known, owner.End(out _, out int? partitions));
        Assert.Equal(2, partitions);
    }

    [Theory]
    [InlineData("Regular", true, 0, true)]
    [InlineData("Regular", true, 2, false)]
    [InlineData("WorldAuthority", true, 0, false)]
    [InlineData("Regular", false, 0, false)]
    [InlineData("Regular", true, null, false)]
    public void A_node_is_idle_only_when_the_cluster_says_it_owns_nothing(string role, bool available, int? parts, bool idle)
    {
        _node = new NodeState("a", role, available, parts);

        Assert.Equal(idle, Owner().RunsNothing());
    }

    [Fact]
    public void A_player_is_left_out_only_when_the_cluster_says_they_are_on_another_node()
    {
        _players[1UL] = "a";
        _players[2UL] = "b";
        ClusterCensusOwner owner = Owner();
        owner.Begin();

        Assert.True(owner.HasPlayer(1UL));
        Assert.False(owner.HasPlayer(2UL));

        // Joined a moment ago, so the cluster's list doesn't have them yet.
        Assert.True(owner.HasPlayer(3UL));
        Assert.Equal(1, _playerReads);
    }

    [Fact]
    public void The_list_of_players_is_read_once_a_pass_even_with_nobody_elsewhere()
    {
        ClusterCensusOwner owner = Owner();
        owner.Begin();
        owner.HasPlayer(1UL);
        owner.HasPlayer(2UL);
        Assert.Equal(1, _playerReads);

        owner.Begin();
        owner.HasPlayer(1UL);
        Assert.Equal(2, _playerReads);
    }

    [Fact]
    public void Everything_is_counted_and_the_pass_says_so_when_the_cluster_cant_tell()
    {
        ClusterCensusOwner owner = Owner();
        owner.Begin();

        Assert.True(owner.Owns(99L));
        Assert.Equal(CensusOwnership.Unknown, owner.End(out _, out _));

        // The next pass asks again.
        _entities[99L] = false;
        owner.Begin();
        Assert.False(owner.Owns(99L));
        Assert.Equal(CensusOwnership.Known, owner.End(out _, out _));
    }

    [Fact]
    public void Nothing_is_asked_while_the_node_isnt_in_its_cluster_yet()
    {
        _node.Available = false;
        ClusterCensusOwner owner = Owner();
        owner.Begin();

        Assert.True(owner.HasPlayer(2UL));
        Assert.Equal(0, _playerReads);
        Assert.Equal(CensusOwnership.Unknown, owner.End(out _, out _));
    }

    [Fact]
    public void A_cluster_without_these_calls_is_asked_once_and_the_census_carries_on()
    {
        int asked = 0;
        var owner = new ClusterCensusOwner(
            _ =>
            {
                asked++;
                throw new NotSupportedException("LocateEntity");
            },
            PlayersElsewhere,
            () => _node);

        owner.Begin();
        Assert.True(owner.Owns(1L));
        Assert.True(owner.Owns(2L));
        owner.Begin();
        Assert.True(owner.Owns(3L));

        Assert.Equal(1, asked);
        Assert.Equal(CensusOwnership.Unknown, owner.End(out _, out _));
    }

    [Fact]
    public void Losing_the_list_of_players_costs_only_the_players()
    {
        int asked = 0;
        _entities[7L] = false;
        _node.Parts = 0;
        var owner = new ClusterCensusOwner(
            id => _entities.TryGetValue(id, out bool own) ? own : null,
            (_, _) =>
            {
                asked++;
                throw new NotSupportedException("OnlinePlayers");
            },
            () => _node);

        for (int pass = 0; pass < 2; pass++)
        {
            owner.Begin();
            Assert.False(owner.Owns(7L));
            Assert.True(owner.HasPlayer(2UL));
            Assert.Equal(CensusOwnership.Known, owner.End(out bool playersKnown, out _));
            Assert.False(playersKnown);
        }

        Assert.Equal(1, asked);
        Assert.True(owner.RunsNothing());
    }

    [Fact]
    public void Losing_the_grids_leaves_the_players_told_apart()
    {
        _players[2UL] = "b";
        var owner = new ClusterCensusOwner(_ => throw new NotSupportedException("LocateEntity"), PlayersElsewhere, () => _node);

        owner.Begin();
        Assert.True(owner.Owns(1L));
        Assert.False(owner.HasPlayer(2UL));
        Assert.Equal(CensusOwnership.Unknown, owner.End(out bool playersKnown, out _));
        Assert.True(playersKnown);
    }

    [Fact]
    public void The_world_authority_says_what_it_is()
    {
        _node.Role = "WorldAuthority";
        ClusterCensusOwner owner = Owner();
        owner.Begin();

        Assert.Equal(CensusOwnership.WorldAuthority, owner.End(out _, out _));
    }

    [Fact]
    public void A_world_authority_that_couldnt_ask_says_it_cant_tell()
    {
        _node.Role = "WorldAuthority";
        ClusterCensusOwner owner = Owner();
        owner.Begin();

        Assert.True(owner.Owns(99L));
        Assert.Equal(CensusOwnership.Unknown, owner.End(out _, out _));
    }

    [Fact]
    public void A_call_that_fails_once_is_asked_again_on_the_next_pass()
    {
        bool failing = true;
        var owner = new ClusterCensusOwner(
            _ => failing ? throw new InvalidOperationException("Not joined yet.") : false,
            PlayersElsewhere,
            () => _node);

        owner.Begin();
        Assert.True(owner.Owns(1L));
        Assert.Equal(CensusOwnership.Unknown, owner.End(out _, out _));

        failing = false;
        owner.Begin();
        Assert.False(owner.Owns(1L));
        Assert.Equal(CensusOwnership.Known, owner.End(out _, out _));
    }

    [Fact]
    public void A_cluster_that_throws_about_itself_never_stops_the_census()
    {
        var owner = new ClusterCensusOwner(_ => null, PlayersElsewhere, () => throw new InvalidOperationException("Leaving."));

        owner.Begin();
        Assert.True(owner.Owns(1L));
        Assert.True(owner.HasPlayer(1UL));
        Assert.Equal(CensusOwnership.Unknown, owner.End(out _, out int? partitions));
        Assert.Null(partitions);
    }

    [Fact]
    public void Without_plugin_services_the_pass_says_it_couldnt_tell()
    {
        var owner = ClusterCensusOwner.For(new ClusterServices(), null);
        owner.Begin();

        Assert.True(owner.Owns(1L));
        Assert.Equal(CensusOwnership.Unknown, owner.End(out _, out int? partitions));
        Assert.Null(partitions);
    }
}
