#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Patching;
using static SenX.Monitor.Contracts.ChatFigure;

namespace SenX.Monitor.Magnetar.Reporting;

/// <summary>
/// Readouts that need no run, through chat commands and the log. They run on demand or once a
/// minute, off every hot path, so ordinary strings are fine here.
/// </summary>
internal static class SpikeReport
{
    private const int PlayersInNet = 10;
    private const int EventsInNet = 5;
    private const int TrendBars = 24;
    private const int TrendSeconds = 3600;
    private const long IdleRowFreshSeconds = 5L;

    // Game chat has no room for a long list, and the Patches tab has them all.
    private const int HealthItemsShown = 10;

    private const string ChatMs = "0.00";

    // The periodic status in the log keeps the three decimals other tools already read.
    private const string LogMs = "0.000";

    private static string Ms(double units, string format = ChatMs) => (units / 10000d).ToString(format, CultureInfo.InvariantCulture);

    private static string N(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    private static string NoData() =>
        FrameEngine.Idle ? "This node runs no part of the world now, so there's nothing to show." : "Monitor has no data yet, try again in a second.";

    // An idle node at full speed still keeps its seconds, so its figures aren't always old.
    private static string IdleTitle(long unitsSinceStart) =>
        FrameEngine.UnitsSinceStartNow() - unitsSinceStart < IdleRowFreshSeconds * Clock.UnitsPerSecond ? "Status, idle" : "Status, idle: from " + LagReport.Ago(unitsSinceStart) + " ago";

    private static string Heading(long unitsSinceStart)
    {
        if (FrameEngine.Paused)
            return "Status, paused";

        return FrameEngine.Idle ? IdleTitle(unitsSinceStart) : "Status";
    }

    /// <summary>The status readout. <paramref name="forLog"/> keeps the log's own number format, which other tools read.</summary>
    public static ChatReport Status(bool forLog = false)
    {
        if (!FrameEngine.Started)
            return "Monitor is waiting for the game to be ready.";

        if (!FrameEngine.TryReadLatest(out RollupRecord row))
            return NoData();

        double frames = row.Frames > 0U ? row.Frames : 1d;
        string ms = forLog ? LogMs : ChatMs;
        var report = new ChatReport().Title(Heading(row.UnitsSinceStart));

        report.Facts(
            Fig("Sim speed", N(row.SimSpeed, "0.00")),
            Fig("Frames/s", N(row.Frames, "0")),
            Fig("Simulated", N(row.SimulatedFrames, "0")),
            Fig("Frame p50", Ms(row.FrameP50, ms), "ms"),
            Fig("Frame p95", Ms(row.FrameP95, ms), "ms"),
            Fig("Frame p99", Ms(row.FrameP99, ms), "ms"),
            Fig("Frame max", Ms(row.FrameMax, ms), "ms"));

        AddHistory(report);

        report.Section("Where the frame went");
        ChatTable parts = report.Table("Part", "ms/f");

        foreach (ScopeDefinition scope in ShownScopes())
        {
            double perFrame = row.ScopeUnits[scope.Id] / frames;
            if (perFrame >= 100d)
                AddScope(parts, scope, perFrame, ms);
        }

        report.Section("Memory");
        report.Facts(
            Fig("GC mode", (GcProbe.IsServerGc ? "Server" : "Workstation") + ", " + GcProbe.LatencyMode),
            Fig("Gen 0/1/2", N(row.Gen0, "0") + " / " + N(row.Gen1, "0") + " / " + N(row.Gen2, "0")),
            Fig("Allocated", N(row.AllocatedKb, "0"), "KB/s"));

        AppendCensus(report);

        report.Section("Monitor");
        report.Facts(
            Fig("Own cost", Ms(row.ScopeUnits[Scope.Monitor] / frames, ms), "ms/f"),
            Fig("Detail timing", N(DetailController.TimedNanosPerFrame / 1000000d, ms), "ms/f"),
            Fig("Detail mode", DetailController.Mode.ToString()),
            Fig("Clock pair", N(Calibration.ClockPairNanos, "0"), "ns"),
            Fig("Overhead taken out", N(Calibration.ReadBiasNanos, "0"), "ns/call"),
            Fig("Timed call", N(Calibration.TimedCallNanos, "0"), "ns"));

        if (ActiveGroupNote() is { Length: > 0 } measuring)
            report.Note(measuring);

        if (Capture.Active)
            report.Note(string.Create(CultureInfo.InvariantCulture, $"Measuring everything, {Capture.SecondsLeft} s left."));

        if (Calibration.SlowClock)
            report.Warning("This machine's clock is slow.");

        return report;
    }

    // The same idea as a status card: sim speed and what's using the frame, over the last hour.
    private static void AddHistory(ChatReport report)
    {
        var rollups = FrameEngine.Rollups;
        long head = rollups.Head;
        long first = Math.Max(rollups.Oldest, head - TrendSeconds);
        long seconds = head - first;

        if (seconds < TrendBars)
            return;

        int partCount = FrameSplit.Names.Length;
        var sim = new double[TrendBars];
        var parts = new double[partCount][];
        var rows = new int[TrendBars];
        var scopes = new double[Scope.Count];

        for (int part = 0; part < partCount; part++)
            parts[part] = new double[TrendBars];

        for (int bar = 0; bar < TrendBars; bar++)
            sim[bar] = double.MaxValue;

        for (long sequence = first; sequence < head; sequence++)
        {
            RollupRecord row = default;
            if (!rollups.TryCopy(sequence, out row))
                continue;

            int bar = (int)((sequence - first) * TrendBars / seconds);
            double frames = Math.Max(row.Frames, 1U);

            for (int scope = 1; scope < Scope.Count; scope++)
                scopes[scope] = row.ScopeUnits[scope] / frames / 10000d;

            double[] split = FrameSplit.Of(id => id < scopes.Length ? scopes[id] : 0d);

            for (int part = 0; part < partCount; part++)
                parts[part][bar] += split[part];

            // The worst second in each bar, because an average would hide a dip.
            sim[bar] = Math.Min(sim[bar], row.SimSpeed);
            rows[bar]++;
        }

        var trends = new List<ChatTrend>(partCount + 1);

        for (int bar = 0; bar < TrendBars; bar++)
            sim[bar] = rows[bar] == 0 ? 0d : sim[bar];

        trends.Add(new ChatTrend("Sim speed", sim, 0d, 1d, N(sim[TrendBars - 1], "0.00")));

        for (int part = 0; part < partCount; part++)
        {
            if (FrameSplit.Names[part] == FrameSplit.IdleName)
                continue;

            double[] values = parts[part];

            for (int bar = 0; bar < TrendBars; bar++)
                values[bar] /= Math.Max(rows[bar], 1);

            if (values.Max() >= 0.1d)
                trends.Add(new ChatTrend(FrameSplit.Names[part], values, 0d, FrameSplit.BudgetMs, N(values[TrendBars - 1] / FrameSplit.BudgetMs * 100d, "0") + "%"));
        }

        report.Trends("Last hour", trends.ToArray());
    }

    /// <summary>
    /// The parts of Update down to the children of Components, in tree order: each part straight after the one it's
    /// inside, because a part includes the ones under it and an indented row reads as part of the row above. The table
    /// declares Components' children after Session's last ones, so walking it in order would put them under Block limits.
    /// </summary>
    internal static IEnumerable<ScopeDefinition> ShownScopes() => ChildrenOf(Scope.Update);

    private static IEnumerable<ScopeDefinition> ChildrenOf(int parent)
    {
        foreach (ScopeDefinition scope in ScopeTable.All)
        {
            if (scope.Parent != parent)
                continue;

            yield return scope;

            if (scope.Id == Scope.Session || scope.Id == Scope.Components)
            {
                foreach (ScopeDefinition child in ChildrenOf(scope.Id))
                    yield return child;
            }
        }
    }

    private static void AddScope(ChatTable table, ScopeDefinition scope, double perFrame, string format = ChatMs)
    {
        table.Nested(DepthOf(scope), scope.Name, Ms(perFrame, format));
    }

    private static int DepthOf(ScopeDefinition scope)
    {
        if (scope.Parent == Scope.Update)
            return 0;

        return scope.Parent == Scope.Session ? 1 : 2;
    }

    /// <summary>The players online, or a dash when a cluster node couldn't tell which are its own.</summary>
    internal static string Players(uint online, uint elsewhere) => elsewhere == Census.PlayersUnknown ? "-" : N(online, "0");

    private static void AppendCensus(ChatReport report)
    {
        CensusRecord census = default;
        long latest = Census.Rows.Head - 1L;

        if (!Census.Rows.TryCopy(latest, out census))
            return;

        report.Section("World");
        report.Facts(
            Fig("Players", Players(census.OnlinePlayers, census.PlayersElsewhere)),
            Fig("Factions", N(census.Factions, "0")),
            Fig("Ping", N(census.PingMeanTenths / 10d, "0.0") + " / " + N(census.PingWorst, "0"), "ms"),
            Fig("Grids", N(census.Grids, "0")),
            Fig("Blocks", N(census.Blocks, "N0")),
            Fig("PCU", N(census.Pcu, "N0")),
            Fig("Characters", N(census.Characters, "0")),
            Fig("Floating", N(census.FloatingObjects, "0")),
            Fig("Voxels", N(census.Voxels, "0")));
    }

    /// <summary>Best, worst and average sim speed from history. Instant, because the tree is always on.</summary>
    public static ChatReport Sim(string[] options)
    {
        if (!TryReadWindow(options, out Window window, out string? problem))
            return problem!;

        return new ChatReport()
            .Title("Sim speed")
            .Facts(
                Fig("Over", N(window.Seconds, "0"), "s"),
                Fig("Best", N(window.BestSim, "0.00")),
                Fig("Worst", N(window.WorstSim, "0.00")),
                Fig("Average", N(window.AverageSim, "0.00")),
                Fig("Worst frame", Ms(window.WorstFrame), "ms"));
    }

    /// <summary>Where frame time went, from history. Instant, because the tree is always on.</summary>
    public static ChatReport Frames(string[] options)
    {
        if (!TryReadWindow(options, out Window window, out string? problem))
            return problem!;

        double available = Math.Max(0d, (1000d / 60d * 10000d) - window.PerFrame(Scope.Frame));

        var report = new ChatReport()
            .Title("Frame time")
            .Facts(
                Fig("Over", N(window.Seconds, "0"), "s"),
                Fig("Sim speed", N(window.AverageSim, "0.00")),
                Fig("Left in a frame", Ms(available), "ms"));

        ChatTable parts = report.Table("Part", "ms/f");

        foreach (ScopeDefinition scope in ShownScopes())
        {
            double perFrame = window.PerFrame(scope.Id);
            if (perFrame >= 10d)
                AddScope(parts, scope, perFrame);
        }

        return report;
    }

    /// <summary>What's crossing the network and who for, from history. Instant, because counting never stops.</summary>
    public static ChatReport Net(string[] options)
    {
        if (!TryReadWindow(options, out Window window, out string? problem))
            return problem!;

        var report = new ChatReport()
            .Title("Network")
            .Facts(
                Fig("Over", N(window.Seconds, "0"), "s"),
                Fig("Sending", N(window.PerSecond(window.SentKb), "0.0"), "KB/s"),
                Fig("Receiving", N(window.PerSecond(window.ReceivedKb), "0.0"), "KB/s"),
                Fig("RPCs in", N(window.PerSecond(window.RpcsIn), "0.0"), "/s"));

        if (window.SentKb > 0L)
        {
            long other = Math.Max(0L, window.SentKb - window.StateSyncKb - window.EventsKb - window.ReplicationKb);

            report.Section("What's being sent");
            report.Facts(
                Fig("State sync", Share(window.StateSyncKb, window)),
                Fig("Events", Share(window.EventsKb, window)),
                Fig("Replication", Share(window.ReplicationKb, window)),
                Fig("Other", Share(other, window)));
        }

        if (NetTraffic.FailedSends > 0L)
            report.Warning(string.Create(CultureInfo.InvariantCulture, $"The network has refused {NetTraffic.FailedSends} packets since the server started."));

        AppendPlayers(report);
        LagReport.AddBackground(report, GroupDimension.RpcsSent, "Biggest events sent", EventsInNet);
        return report;
    }

    private static string Share(long part, Window window) => string.Create(CultureInfo.InvariantCulture, $"{part * 100d / window.SentKb:0}%");

    // From the last census pass, so these are averages over about 30 seconds. Names are for admins only.
    private static void AppendPlayers(ChatReport report)
    {
        Span<CensusPlayer> players = stackalloc CensusPlayer[Census.MaxPlayers];
        Span<CensusFaction> factions = stackalloc CensusFaction[Census.MaxFactions];

        if (!Census.TryCopyDetail(players, factions, out int count, out int _, out int _, out long _) || count == 0)
            return;

        var rows = new List<CensusPlayer>(count);

        for (int i = 0; i < count; i++)
            rows.Add(players[i]);

        report.Section("Players");
        ChatTable table = report.Table("Player", "To them", "From them", "RPC/s", "Ping", "Queue");

        foreach (CensusPlayer player in rows.OrderByDescending(row => row.SentBytesPerSecond).Take(PlayersInNet))
        {
            table.Row(
                LagReport.OwnerName(player.IdentityId),
                N(player.SentBytesPerSecond / 1024d, "0.0"),
                N(player.ReceivedBytesPerSecond / 1024d, "0.0"),
                N(player.RpcsPerSecond, "0"),
                N(player.PingMs, "0"),
                N(player.QueuedBytes / 1024d, "0.0"));
        }

        report.Note("To them and From them are KB/s, Ping is ms, Queue is KB.");
    }

    private static bool TryReadWindow(string[] options, out Window window, out string? problem)
    {
        window = new Window();
        problem = null;

        CaptureArgs? args = CaptureArgs.ParseWindow(options, out string? error);
        if (args == null)
        {
            problem = error;
            return false;
        }

        if (!FrameEngine.Started)
        {
            problem = "Monitor is waiting for the game to be ready.";
            return false;
        }

        var rollups = FrameEngine.Rollups;
        long head = rollups.Head;

        for (long sequence = Math.Max(rollups.Oldest, head - args.Seconds); sequence < head; sequence++)
        {
            RollupRecord row = default;
            if (rollups.TryCopy(sequence, out row))
                window.Add(row);
        }

        if (window.Seconds == 0)
        {
            problem = NoData();
            return false;
        }

        return true;
    }

    // Adds up seconds of history for the commands that can answer without timing anything extra.
    private sealed class Window
    {
        private readonly long[] _scopes = new long[Scope.Count];
        private long _frames;
        private double _simTotal;

        public int Seconds { get; private set; }

        public double BestSim { get; private set; }

        public double WorstSim { get; private set; } = double.MaxValue;

        public double WorstFrame { get; private set; }

        public double AverageSim => Seconds == 0 ? 0d : _simTotal / Seconds;

        public long SentKb { get; private set; }

        public long ReceivedKb { get; private set; }

        public long StateSyncKb { get; private set; }

        public long EventsKb { get; private set; }

        public long ReplicationKb { get; private set; }

        public long RpcsIn { get; private set; }

        public double PerSecond(long total) => total / (double)Math.Max(Seconds, 1);

        public double PerFrame(int scope) => _scopes[scope] / (double)Math.Max(_frames, 1L);

        public void Add(RollupRecord row)
        {
            SentKb += row.SentKb;
            ReceivedKb += row.ReceivedKb;
            StateSyncKb += row.StateSyncKb;
            EventsKb += row.EventsKb;
            ReplicationKb += row.ReplicationKb;
            RpcsIn += row.RpcsIn;

            double sim = row.SimSpeed;

            Seconds++;
            _simTotal += sim;
            _frames += row.Frames;
            BestSim = Math.Max(BestSim, sim);
            WorstSim = Math.Min(WorstSim, sim);
            WorstFrame = Math.Max(WorstFrame, row.FrameMax);

            RollupRecord copy = row;
            for (int scope = 1; scope < Scope.Count; scope++)
                _scopes[scope] += copy.ScopeUnits[scope];
        }
    }

    private static string ActiveGroupNote()
    {
        SiteGroup[] groups = DetailController.Groups;
        if (DetailController.Mode != DetailMode.Grouped || groups.Length == 0)
            return string.Empty;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"Measuring {groups[DetailController.ActiveGroup].Name}, {DetailController.FramesIntoTurn} of {DetailController.TurnFrames} frames in.");
    }

    public static ChatReport Sites()
    {
        SiteGroup[] groups = DetailController.Groups;
        if (groups.Length == 0)
            return "Detail hasn't started yet. It starts after a 30 second warm-up.";

        var report = new ChatReport().Title("Detail sites");

        for (int g = 0; g < groups.Length; g++)
        {
            bool active = DetailController.Mode == DetailMode.Grouped && g == DetailController.ActiveGroup;
            int shift = DetailController.ShiftOf(g);
            string sampling = shift == 0 ? "every call" : "1 call in " + (1 << shift).ToString(CultureInfo.InvariantCulture);

            report.Section(groups[g].Name + (active ? ", measuring now" : string.Empty) + ", " + sampling);
            ChatTable table = report.Table("Site", "Calls/f", "Main", "Frame", "Work", ThreadTags.Header);

            foreach (int site in groups[g].Sites)
            {
                double frame = DetailController.FrameUnitsDuring(site);
                double main = DetailController.MainUnitsPerFrame(site);
                double share = frame > 0d ? main / frame * 100d : 0d;
                string nested = SiteGroups.IsNested(site) ? " (inside another site)" : string.Empty;

                table.Row(
                    SiteGroups.Name(site) + nested,
                    N(DetailController.CallsPerFrame(site), "0.0"),
                    Ms(main),
                    N(share, "0.0") + "%",
                    Ms(DetailController.WorkerUnitsPerFrame(site)),
                    ThreadTags.Tag(main, DetailController.WorkerUnitsPerFrame(site)));
            }
        }

        report.Note("Main and Work are ms/f. " + ThreadTags.Note);

        return report.Facts(
            Fig("Threads without a block", N(ThreadBlocks.Unattached, "0")),
            Fig("Keys named", N(Hooks.KeyNames.Count, "0")),
            Fig("Slot faults", N(Hooks.SlotMeta.Faults, "0")));
    }

    /// <summary>What Monitor patched. Chat lists the first few problems, and the log passes more to list them all.</summary>
    public static ChatReport Patches(int shown = HealthItemsShown)
    {
        // Read once, so the figures can't disagree if something patches partway through.
        IReadOnlyList<SiteResult> results = PatchEngine.Results;

        int ok = results.Count(r => r.State == SiteState.Ok);
        int drifted = results.Count(r => r.State == SiteState.Drifted);
        int unavailable = results.Count(r => r.State == SiteState.Unavailable);
        int takenOver = results.Count(r => r.State == SiteState.TakenOver);
        int refused = results.Count(r => r.State == SiteState.Refused);

        var report = new ChatReport()
            .Title("Monitor health")
            .Facts(
                Fig("Methods patched", N(PatchEngine.PatchedMethods, "0")),
                Fig("Took", N(PatchEngine.LoadMilliseconds, "0"), "ms"),
                Fig("Sites ok", N(ok, "0")),
                Fig("Drifted", N(drifted, "0")),
                Fig("Unavailable", N(unavailable, "0")),
                Fig("Taken over", N(takenOver, "0")),
                Fig("Left alone", N(refused, "0")));

        if (PatchEngine.TakenOverNote(results) is { } note)
            report.Warning(note + ".");

        List<SiteResult> problems = results.Where(r => r.State != SiteState.Ok).ToList();

        foreach (SiteResult result in problems.Take(shown))
        {
            string who = result.State == SiteState.TakenOver ? "in a method rewritten by " + string.Join(", ", result.TakenBy) : result.Note;

            report.Item(string.Create(CultureInfo.InvariantCulture, $"{StateName(result.State)}: {result.Target.Name} in {result.Caller}, {result.Patched} of {result.Target.Expected} call sites {who}").TrimEnd());
        }

        if (problems.Count > shown)
            report.Text("And " + N(problems.Count - shown, "0") + " more. The server log lists them all.");

        return report;
    }

    // The same words as the counts above.
    private static string StateName(SiteState state) => state switch
    {
        SiteState.Drifted => "Drifted",
        SiteState.Unavailable => "Unavailable",
        SiteState.TakenOver => "Taken over",
        SiteState.Refused => "Left alone",
        _ => "Ok",
    };
}
