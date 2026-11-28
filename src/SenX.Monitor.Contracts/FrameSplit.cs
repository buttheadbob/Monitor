#nullable enable
using System;

namespace SenX.Monitor.Contracts;

/// <summary>Splits a frame into parts that are each counted once. Quasar and the worker share this, so their answers match.</summary>
public static class FrameSplit
{
    /// <summary>A frame's budget. Past this, the server can't keep 60 frames a second, so sim speed falls.</summary>
    public const double BudgetMs = 1000d / 60d;

    public const string IdleName = "Idle";

    /// <summary>The parts, in the order <see cref="Of"/> gives them.</summary>
    public static readonly string[] Names =
    {
        "Physics", "Entities", "Session components", "Network", "Replication", "Callbacks", "GPS", "Plugins", "Monitor", "Other", IdleName,
    };

    /// <summary>A frame's time by part, from a way to read a scope. Children come out of their parents, so nothing counts twice.</summary>
    public static double[] Of(Func<int, double> scope)
    {
        double physics = scope(HistoryScopes.Physics);
        double entities = scope(HistoryScopes.EntitiesBefore) + scope(HistoryScopes.EntitiesAfter)
                          + scope(HistoryScopes.EntitiesSimulate) + scope(HistoryScopes.EntitiesOnce);
        double session = Math.Max(0d, scope(HistoryScopes.Components) - physics - entities);
        double network = scope(HistoryScopes.Network);
        double replication = scope(HistoryScopes.ReplicationBefore) + scope(HistoryScopes.ReplicationSend);
        double callbacks = scope(HistoryScopes.RunCallbacks);
        double gps = scope(HistoryScopes.Gps);
        double plugins = scope(HistoryScopes.Plugins);
        double monitor = scope(HistoryScopes.Monitor);

        double frame = scope(HistoryScopes.Frame);
        double known = physics + entities + session + network + replication + callbacks + gps + plugins + monitor;

        return new[] { physics, entities, session, network, replication, callbacks, gps, plugins, monitor, Math.Max(0d, frame - known), Math.Max(0d, BudgetMs - frame) };
    }

    /// <summary>
    /// The same split from a point's scopes, written into <paramref name="parts"/> (at least <see cref="Names"/>.Length long), so a
    /// caller that splits many points allocates nothing for each one. A scope past the end of <paramref name="scopes"/> reads zero.
    /// </summary>
    public static void Of(float[] scopes, double[] parts)
    {
        if (parts.Length < Names.Length)
            throw new ArgumentException("There must be a place for every part of a frame.", nameof(parts));

        double physics = At(scopes, HistoryScopes.Physics);
        double entities = At(scopes, HistoryScopes.EntitiesBefore) + At(scopes, HistoryScopes.EntitiesAfter)
                          + At(scopes, HistoryScopes.EntitiesSimulate) + At(scopes, HistoryScopes.EntitiesOnce);
        double session = Math.Max(0d, At(scopes, HistoryScopes.Components) - physics - entities);
        double network = At(scopes, HistoryScopes.Network);
        double replication = At(scopes, HistoryScopes.ReplicationBefore) + At(scopes, HistoryScopes.ReplicationSend);
        double callbacks = At(scopes, HistoryScopes.RunCallbacks);
        double gps = At(scopes, HistoryScopes.Gps);
        double plugins = At(scopes, HistoryScopes.Plugins);
        double monitor = At(scopes, HistoryScopes.Monitor);

        double frame = At(scopes, HistoryScopes.Frame);
        double known = physics + entities + session + network + replication + callbacks + gps + plugins + monitor;

        parts[0] = physics;
        parts[1] = entities;
        parts[2] = session;
        parts[3] = network;
        parts[4] = replication;
        parts[5] = callbacks;
        parts[6] = gps;
        parts[7] = plugins;
        parts[8] = monitor;
        parts[9] = Math.Max(0d, frame - known);
        parts[10] = Math.Max(0d, BudgetMs - frame);
    }

    private static double At(float[] scopes, int id) => id < scopes.Length ? scopes[id] : 0d;
}
