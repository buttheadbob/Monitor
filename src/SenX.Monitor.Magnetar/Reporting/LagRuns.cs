#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PluginSdk.Commands;
using Sandbox.Game.Entities;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Patching;
using VRage.Game.Entity;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>What a lag-finding command shows. Every run measures everything, so this only picks the rows.</summary>
internal enum LagView
{
    Grids,
    BlockTypes,
    Blocks,
    Players,
    Factions,
    Scripts,
    Session,
    Entities,
    Logic,
    Callbacks,
    Rpcs,
    Mods,
    Physics,
    Diagnose,
}

/// <summary>
/// Starts a lag-finding command and replies when it finishes. Detail switches to Everything for the
/// run and goes back by itself. Runs on the game thread, on demand only.
/// </summary>
internal static class LagRuns
{
    // Game chat has little room, so diagnose's many lists are short there unless --top says otherwise.
    private const int InGameDiagnoseRows = 3;

    public static ChatReport Start(CommandContext context, LagView view, string label, string[] words)
    {
        CaptureArgs? args = CaptureArgs.Parse(words, out string? error, OptionText(view));
        if (args == null)
            return error!;

        if (args.Gps && context.Caller.IdentityId == 0L)
            return "--gps can only be used by a player.";

        if (args.ForPhysicsOnly)
        {
            if (view != LagView.Physics)
                return "--inspect and --takeme only work with !monitor physics.";

            return FollowUp(context, args);
        }

        string? problem = args.ProblemWith(OptionsFor(view));
        if (problem != null)
            return problem;

        // A run can take minutes, so this is said before it starts, not after.
        if (args.Alloc && !GcProbe.CanReadThreadAllocation)
            return AdminActions.AllocsUnavailable;

        if (args.Alloc && !Allocations.Enabled)
            return "--alloc needs Who allocates. Turn it on with !monitor advanced allocs on, then run again.";

        if (args.Alloc && Allocations.Fault != null)
            return AdminActions.AllocsNoMemory;

        CaptureFilter? filter = BuildFilter(context, args, out error);
        if (error != null)
            return error;

        if (view == LagView.Diagnose && ChatReply.StyleFor(context) == ChatStyle.InGame)
            args.DefaultTopTo(InGameDiagnoseRows);

        bool wantsClusters = view == LagView.Physics || view == LagView.Diagnose;
        string? clusterProblem = wantsClusters ? PatchEngine.ClusterTurnProblem() : null;

        CaptureStart started = Capture.TryStart(
            args.Seconds,
            filter,
            result => Finish(context, view, args, result, clusterProblem),
            wantsClusters && clusterProblem == null,
            view.ToString().ToLowerInvariant(),
            GameNames.Short(context.Caller.Name));

        if (started != CaptureStart.Started)
            return RunWords.Refused(started);

        // Plugins and player tests wait their turn after this, as they do after any other run.
        ServerApi.Instance.NoteTriggeredRun(args.Seconds);

        var reply = new ChatReport().Text(args.Alloc
            ? string.Create(CultureInfo.InvariantCulture, $"Measuring {label} for {args.Seconds} s, ranked by memory allocated. Results follow when it's done.")
            : string.Create(CultureInfo.InvariantCulture, $"Measuring {label} for {args.Seconds} s, with every call timed. Results follow when it's done."));

        return args.Seconds > RunWords.LongRunSeconds ? reply.Text(RunWords.LongRunNote) : reply;
    }

    /// <summary>The options a command takes, in the same order as its usage line, for the reply to an unknown one.</summary>
    internal static string OptionText(LagView view)
    {
        CaptureOptions options = OptionsFor(view);
        string text = "--secs=N --top=N";

        if (options.Has(CaptureOptions.Filters))
        {
            text += options.Has(CaptureOptions.GridsOnly)
                ? " --grid=ID --this --player=NAME --faction=TAG --noblocks --block=TYPE"
                : " --grid=ID --this --player=NAME --faction=TAG --block=TYPE";
        }

        if (options.Has(CaptureOptions.Alloc))
            text += " --alloc";

        if (options.Has(CaptureOptions.Details))
            text += " --details";

        if (options.Has(CaptureOptions.Gps))
            text += " --gps";

        if (view == LagView.Physics)
            text += " --inspect=N --takeme=N --takeme=done";

        return text;
    }

    internal static CaptureOptions OptionsFor(LagView view)
    {
        switch (view)
        {
            case LagView.Grids:
                return CaptureOptions.Filters | CaptureOptions.GridsOnly | CaptureOptions.Gps | CaptureOptions.Details | CaptureOptions.Alloc;
            case LagView.Players:
            case LagView.Factions:
                return CaptureOptions.Filters | CaptureOptions.GridsOnly | CaptureOptions.Alloc;

            // Every row is a block, or a programmable block's script, so leaving blocks out would leave nothing.
            case LagView.BlockTypes:
            case LagView.Blocks:
            case LagView.Scripts:
                return CaptureOptions.Filters | CaptureOptions.Alloc;
            case LagView.Session:
            case LagView.Entities:
            case LagView.Logic:
            case LagView.Callbacks:
            case LagView.Mods:
                return CaptureOptions.Alloc;
            case LagView.Diagnose:
                return CaptureOptions.Details;
            default:
                return CaptureOptions.None;
        }
    }

    private static ChatReport FollowUp(CommandContext context, CaptureArgs args)
    {
        // Each reads what the last run found, so anything else given with it would be quietly ignored.
        if (args.OptionsGiven > 1)
            return "--inspect and --takeme read the last result, so they take no other options.";

        ulong caller = ChatReply.CallerKey(context);

        if (args.Inspect.HasValue)
            return ClusterReport.Inspect(caller, args.Inspect.Value);

        if (context.Caller.IdentityId == 0L)
            return "--takeme can only be used by a player.";

        if (args.TakeMeDone)
            return ClusterReport.Back(context.Caller.SteamId, context.Caller.IdentityId);

        return ClusterReport.TakeMe(caller, context.Caller.SteamId, context.Caller.IdentityId, args.TakeMe!.Value);
    }

    private static void Finish(CommandContext context, LagView view, CaptureArgs args, CaptureResult? result, string? clusterProblem)
    {
        try
        {
            if (result == null)
            {
                // An admin asked for this, so it isn't a failure, and whoever started the run hears why it ended.
                if (Capture.Stopped)
                {
                    context.Respond(RunWords.Stopped);
                    return;
                }

                MonitorLog.Error("Monitor's measurement failed.", Capture.Fault ?? new InvalidOperationException("No result."));
                context.Respond("The measurement failed. The details are in the server log.");
                return;
            }

            ChatReport report = LagReport.Build(view, args, result, clusterProblem, ChatReply.CallerKey(context));
            MonitorLog.Info(report.ToString());
            ChatReply.Send(context, report);

            RunService.Publish(result, clusterProblem, GameNames.Short(context.Caller.Name));

            if (args.Gps && view == LagView.Grids)
            {
                int sent = GpsMarkers.SendTopGrids(context.Caller.IdentityId, result, args.Top, args.Alloc);
                context.Respond((sent == 1 ? "Sent 1 GPS marker." : "Sent " + sent.ToString(CultureInfo.InvariantCulture) + " GPS markers.") + " !monitor cleangps removes them.");
            }
        }
        catch (Exception exception)
        {
            MonitorLog.Error("Monitor could not report a measurement.", exception);
        }
    }

    private static CaptureFilter? BuildFilter(CommandContext context, CaptureArgs args, out string? error)
    {
        error = null;
        long gridId = args.GridId;

        if (args.This)
        {
            if (PlayerCommands.PlayerIn(context) == null)
            {
                error = "--this only works for a player in the game. Use --grid=ID.";
                return null;
            }

            MyCubeGrid? grid = ControlledGrid(context.Caller.SteamId);
            if (grid == null)
            {
                error = "--this needs you to be controlling a grid.";
                return null;
            }

            gridId = grid.EntityId;
        }

        return BuildFilter(gridId, args.Player, args.Faction, args.NoBlocks, args.BlockType, out error);
    }

    /// <summary>Turns what to limit a run to into a filter, however it was asked for. Game thread only.</summary>
    internal static CaptureFilter? BuildFilter(long gridId, string? playerName, string? factionName, bool noBlocks, string? blockType, out string? error)
    {
        error = null;
        var filter = new CaptureFilter { GridId = gridId, GridsOnly = noBlocks };

        if (filter.GridId != 0L && !(MyEntities.TryGetEntityById(filter.GridId, out MyEntity entity) && entity is MyCubeGrid))
        {
            error = "No grid has the id " + filter.GridId.ToString(CultureInfo.InvariantCulture) + ".";
            return null;
        }

        if (!string.IsNullOrWhiteSpace(playerName))
        {
            MyIdentity? identity = FindPlayer(playerName!, out int alike);

            if (alike > 1)
            {
                error = alike.ToString(CultureInfo.InvariantCulture) + " identities are called '" + playerName + "'. Use sid/STEAMID or the identity id.";
                return null;
            }

            if (identity == null)
            {
                error = "No player matches '" + playerName + "'. Use a name, an identity id, or sid/STEAMID.";
                return null;
            }

            filter.Owners = new[] { identity.IdentityId };
        }

        if (!string.IsNullOrWhiteSpace(factionName))
        {
            MyFaction? faction = FindFaction(factionName!);
            if (faction == null)
            {
                error = "No faction matches '" + factionName + "'. Use a tag, a name or a faction id.";
                return null;
            }

            long[] members = faction.Members.Keys.ToArray();
            Array.Sort(members);

            // Both must hold, so a player in a faction is that player, and not the whole faction.
            filter.Owners = filter.Owners == null ? members : filter.Owners.Where(owner => Array.BinarySearch(members, owner) >= 0).ToArray();

            if (filter.Owners.Length == 0)
            {
                error = "That player isn't in that faction.";
                return null;
            }
        }

        if (!string.IsNullOrWhiteSpace(blockType))
        {
            filter.BlockTypes = BlockClasses.Matching(blockType!);

            // Nothing matching is most likely a typo, and a run that finds nothing would hide that.
            if (filter.BlockTypes.Length == 0)
            {
                error = "No block class has '" + blockType + "' in its name.";
                return null;
            }
        }

        bool narrowed = filter.GridId != 0L || filter.Owners != null || filter.GridsOnly || filter.BlockTypes != null;
        return narrowed ? filter : null;
    }

    // A name can belong to more than one identity, and then picking one would measure the wrong player.
    private static MyIdentity? FindPlayer(string text, out int alike)
    {
        alike = 0;

        // Null while the session loads or unloads.
        if (MySession.Static?.Players is not { } players)
            return null;

        if (text.StartsWith("sid/", StringComparison.OrdinalIgnoreCase) && ulong.TryParse(text.Remove(0, 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong steamId))
            return players.TryGetIdentity(players.TryGetIdentityId(steamId));

        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long identityId))
            return players.TryGetIdentity(identityId);

        List<MyIdentity> named = players.GetAllIdentities().Where(identity => string.Equals(identity.DisplayName, text, StringComparison.OrdinalIgnoreCase)).ToList();
        alike = named.Count;
        return named.Count == 1 ? named[0] : null;
    }

    private static MyFaction? FindFaction(string text)
    {
        if (MySession.Static?.Factions is not { } factions)
            return null;

        foreach (KeyValuePair<long, MyFaction> faction in factions)
        {
            if (string.Equals(faction.Value.Tag, text, StringComparison.OrdinalIgnoreCase)
                || string.Equals(faction.Value.Name, text, StringComparison.OrdinalIgnoreCase)
                || faction.Key.ToString(CultureInfo.InvariantCulture) == text)
            {
                return faction.Value;
            }
        }

        return null;
    }

    /// <summary>The grid a player is controlling, if any.</summary>
    internal static MyCubeGrid? ControlledGrid(ulong steamId)
    {
        if (MySession.Static?.Players is not { } players || !players.TryGetPlayerBySteamId(steamId, out var player))
            return null;

        MyEntity? entity = player.Controller?.ControlledEntity?.Entity;

        while (entity != null)
        {
            if (entity is MyCubeGrid grid)
                return grid;

            entity = entity.Parent;
        }

        return null;
    }
}
