#nullable enable
using System;
using System.Collections.Generic;
using SenX.Monitor.Core;

namespace SenX.Monitor.Magnetar.World;

/// <summary>
/// Asks Magnetar's cluster services which grids, characters and players are this node's. A node holds copies of what
/// other nodes run near its edges, and counting those here too would count them twice. When the cluster can't say, for
/// however long, the pass says so and everything from then on is counted. Grids and players are asked about apart, so
/// losing one doesn't cost the other. Nothing it's asked ever throws.
/// </summary>
internal sealed class ClusterCensusOwner : ICensusOwner
{
    private const string WorldAuthorityRole = "WorldAuthority";

    private enum Question
    {
        Node,
        Grids,
        Players,
    }

    private readonly Func<long, bool?> _owns;
    private readonly Func<string, HashSet<ulong>, bool> _playersElsewhere;
    private readonly Func<NodeState?> _node;
    private readonly HashSet<ulong> _elsewhere = [];
    private readonly HashSet<Question> _missing = [];
    private readonly HashSet<Question> _failureTold = [];
    private bool _playersRead;
    private bool _gridsUnknown;
    private bool _playersUnknown;
    private bool _partsTold;

    /// <param name="owns">Whether an entity is this node's own, or null when the cluster can't say.</param>
    /// <param name="playersElsewhere">Adds the players on other nodes than the one named. False when the cluster can't say.</param>
    /// <param name="node">What the cluster says about this node, or null when nothing answers.</param>
    internal ClusterCensusOwner(Func<long, bool?> owns, Func<string, HashSet<ulong>, bool> playersElsewhere, Func<NodeState?> node)
    {
        _owns = owns;
        _playersElsewhere = playersElsewhere;
        _node = node;
    }

    /// <summary>With no client nothing can be asked. Whatever kept Monitor from getting one has already been logged.</summary>
    public static ClusterCensusOwner For(ClusterServices services, object? client)
    {
        if (client == null)
        {
            MonitorLog.AlwaysWarning("Monitor can't use Magnetar's cluster services, for the reason logged just before this, so it can't ask the cluster which grids and players are this node's. Its counts can hold copies from other nodes, and an idle node can look like lag. Everything else still works.");
            return new ClusterCensusOwner(static _ => null, static (_, _) => false, services.Node);
        }

        // Looked up when first asked for, so one that's gone fails there and is told about there.
        var owns = new Lazy<Func<long, bool?>>(() => services.Ownership(client));
        var players = new Lazy<Func<string, HashSet<ulong>, bool>>(() => services.PlayersElsewhere(client));
        return new ClusterCensusOwner(id => owns.Value(id), (node, elsewhere) => players.Value(node, elsewhere), services.Node);
    }

    public void Begin()
    {
        _elsewhere.Clear();
        _playersRead = false;

        bool unavailable = _missing.Contains(Question.Node) || ReadNode() is not { Available: true };
        _gridsUnknown = unavailable || _missing.Contains(Question.Grids);
        _playersUnknown = unavailable || _missing.Contains(Question.Players);
    }

    public bool Owns(long entityId)
    {
        if (_gridsUnknown)
            return true;

        try
        {
            if (_owns(entityId) is { } own)
                return own;

            _gridsUnknown = true;
        }
        catch (Exception exception)
        {
            Fail(Question.Grids, exception);
        }

        return true;
    }

    public bool HasPlayer(ulong steamId)
    {
        if (_playersUnknown)
            return true;

        if (!_playersRead)
        {
            _playersRead = true;
            ReadPlayers();
        }

        return !_elsewhere.Contains(steamId);
    }

    public CensusOwnership End(out bool playersKnown, out int? partitions)
    {
        NodeState? node = _missing.Contains(Question.Node) ? null : ReadNode();
        partitions = node?.Parts;
        playersKnown = !_playersUnknown;

        // Before its role: a World Authority that couldn't ask may have counted copies too.
        if (_gridsUnknown)
            return CensusOwnership.Unknown;

        return IsWorldAuthority(node) ? CensusOwnership.WorldAuthority : CensusOwnership.Known;
    }

    /// <summary>True while this node owns no part of the world, which is when it steps slowly on purpose. False when the cluster can't say.</summary>
    public bool RunsNothing()
    {
        // Without its own grids told apart, no count can bear the cluster out.
        if (_missing.Contains(Question.Node) || _missing.Contains(Question.Grids) || ReadNode() is not { Available: true } node || IsWorldAuthority(node))
            return false;

        if (node.Parts == null && !_partsTold)
        {
            _partsTold = true;
            MonitorLog.AlwaysWarning("The cluster doesn't say how many parts of the world this node runs, so Monitor can't show it, and an idle node can look like lag. Everything else still works.");
        }

        return node.Parts == 0;
    }

    private static bool IsWorldAuthority(NodeState? node) => string.Equals(node?.Role, WorldAuthorityRole, StringComparison.Ordinal);

    // The census stops for good on anything thrown at it, and not knowing for one pass is no reason for that.
    private NodeState? ReadNode()
    {
        try
        {
            return _node();
        }
        catch (Exception exception)
        {
            Fail(Question.Node, exception);
            return null;
        }
    }

    // The cluster's list runs a second or two behind, so someone who isn't on it yet is taken to be here.
    private void ReadPlayers()
    {
        try
        {
            if (ReadNode()?.Node is not { Length: > 0 } node || !_playersElsewhere(node, _elsewhere))
                _playersUnknown = true;
        }
        catch (Exception exception)
        {
            Fail(Question.Players, exception);
        }
    }

    // A Magnetar without these calls would throw on every one, so it isn't asked again. Anything else can pass, and the next
    // pass asks. Each is said once.
    private void Fail(Question asked, Exception exception)
    {
        if (asked != Question.Players)
            _gridsUnknown = true;

        if (asked != Question.Grids)
        {
            _playersUnknown = true;

            // The list can be half read.
            _elsewhere.Clear();
        }

        if (exception is NotSupportedException or MissingMemberException or TypeLoadException)
        {
            if (_missing.Add(asked))
                MonitorLog.Error(Lost(asked) + ", until Monitor or Magnetar is updated. Everything else still works.", exception);
        }
        else if (_failureTold.Add(asked))
        {
            MonitorLog.Error(Lost(asked) + ", until it answers.", exception);
        }
    }

    private static string Lost(Question asked) => asked switch
    {
        Question.Players => "Monitor couldn't ask the cluster which players are on this node, so its player count can hold players on other nodes",
        Question.Grids => "Monitor couldn't ask the cluster which grids are this node's, so its counts can hold copies from other nodes and an idle node can look like lag",
        _ => "Monitor couldn't ask the cluster about this node, so its counts can hold copies from other nodes and an idle node can look like lag",
    };
}
