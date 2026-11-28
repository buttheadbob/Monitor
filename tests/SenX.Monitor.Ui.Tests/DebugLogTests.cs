using System.Globalization;
using Microsoft.Extensions.Logging;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>The Debug logs flag is one per process, so these run alone.</summary>
[CollectionDefinition(nameof(DebugLogTests), DisableParallelization = true)]
public sealed class DebugLogCollection
{
}

[Collection(nameof(DebugLogTests))]
public sealed class DebugLogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "monitor-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        MonitorDebugLogs.On = false;

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Debug_logs_follow_the_saved_setting()
    {
        var settings = new MonitorSettings(_directory);

        settings.ChangeTriggers(limits => limits.DebugLogs = true);
        Assert.True(MonitorDebugLogs.On);
        Assert.True(new MonitorSettings(_directory).Triggers.DebugLogs);

        settings.ChangeTriggers(limits => limits.DebugLogs = false);
        Assert.False(MonitorDebugLogs.On);
    }

    [Fact]
    public void Monitors_log_lines_below_errors_wait_for_debug_logs()
    {
        var lines = new ListLogger();
        IMonitorLogger logger = MonitorLogging.Wrap(lines);

        MonitorDebugLogs.On = false;
        Assert.False(logger.IsEnabled(MonitorLogLevel.Debug));
        logger.LogWarning("hidden");
        logger.LogDebug(null, "hidden too");
        logger.LogError("shown");

        MonitorDebugLogs.On = true;
        Assert.True(logger.IsEnabled(MonitorLogLevel.Debug));
        logger.LogWarning("shown once on");
        logger.LogDebug(null, "and debug");

        Assert.Equal(["shown", "shown once on", "and debug"], lines.Lines);
        Assert.Equal([LogLevel.Error, LogLevel.Warning, LogLevel.Debug], lines.Levels);
    }

    [Fact]
    public void A_services_lines_go_under_its_own_category_with_named_values()
    {
        using var factory = new ListLoggers();
        IMonitorLogger logger = MonitorLogging.For<MonitorRuns>(factory);

        logger.LogError("Monitor is measuring {Server} for {Seconds} s, for {RequestedBy}.", "Main", 30, "PluginX");

        Assert.Equal(typeof(MonitorRuns).FullName, Assert.Single(factory.Categories));
        Assert.Equal(["Monitor is measuring Main for 30 s, for PluginX."], factory.Logger.Lines);

        IReadOnlyList<KeyValuePair<string, object?>> values = Assert.Single(factory.Logger.Values);
        Assert.Equal(["Server", "Seconds", "RequestedBy", "{OriginalFormat}"], values.Select(value => value.Key), StringComparer.Ordinal);
        Assert.Equal(["Main", 30, "PluginX", "Monitor is measuring {Server} for {Seconds} s, for {RequestedBy}."], values.Select(value => value.Value));
    }

    [NeedsLocaleDataFact("culture:de-DE")]
    public void Templates_fill_in_order_whatever_the_machines_language()
    {
        CultureInfo was = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("1.5 s on Main, (null) left {Extra}.", MonitorLogText.Fill("{Seconds} s on {Server}, {Left} left {Extra}.", [1.5, "Main", null]));
            Assert.Equal("No holes {here}.", MonitorLogText.Fill("No holes {here}.", []));
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }

    [Fact]
    public void Who_changed_the_live_server_is_logged_with_debug_logs_off()
    {
        var servers = new ScriptedServers();
        var settings = new MonitorSettings(_directory);
        var store = new HistoryStore(_directory, settings, NoLog.Instance);
        var runs = new MonitorRuns(servers, _directory, settings, new NoLifetime(), NoLog.Instance);
        var baselines = new MonitorBaselines(store, settings, NoLog.Instance);
        var incidents = new MonitorIncidents(servers, _directory, settings, baselines, NoLog.Instance);
        using var collector = new MonitorCollector(servers, store, incidents, runs, settings, NoLog.Instance);
        var lines = new ListLogger();
        var api = new MonitorApi(servers, store, new HistoryWindows(store), runs, collector, incidents, settings, new NoLifetime(), MonitorLogging.Wrap(lines));

        MonitorDebugLogs.On = false;
        api.NoteRequest("PluginX", "audit 3 patched methods for 10 s");

        Assert.Equal(["PluginX asked Monitor to audit 3 patched methods for 10 s."], lines.Lines);
    }

    [Fact]
    public void Debug_lines_reach_a_host_that_writes_only_warnings()
    {
        // Quasar writes only warnings and worse outside development, and Monitor can't change that.
        var lines = new ListLogger { Least = LogLevel.Warning };
        IMonitorLogger logger = MonitorLogging.Wrap(lines);

        MonitorDebugLogs.On = true;
        Assert.True(logger.IsEnabled(MonitorLogLevel.Debug));
        logger.LogDebug(null, "Monitor could not pull history from {Server}.", "Main");

        Assert.Equal(["Monitor could not pull history from Main."], lines.Lines);
        Assert.Equal([LogLevel.Warning], lines.Levels);

        MonitorDebugLogs.On = false;
        logger.LogDebug(null, "hidden");
        Assert.Single(lines.Lines);
    }

    [Fact]
    public void Who_asked_is_a_note_not_an_error_and_is_written_with_debug_logs_off()
    {
        var warnings = new ListLogger { Least = LogLevel.Warning };
        var information = new ListLogger { Least = LogLevel.Information };

        MonitorDebugLogs.On = false;
        MonitorLogging.Wrap(warnings).LogNote("{RequestedBy} asked Monitor to {What}.", "PluginX", "audit 3 patched methods for 10 s");
        MonitorLogging.Wrap(information).LogNote("{RequestedBy} asked Monitor to {What}.", "PluginX", "audit 3 patched methods for 10 s");

        Assert.Equal(["PluginX asked Monitor to audit 3 patched methods for 10 s."], warnings.Lines);
        Assert.Equal([LogLevel.Warning], warnings.Levels);
        Assert.Equal([LogLevel.Information], information.Levels);
    }

    [Fact]
    public void A_note_is_an_error_only_on_a_host_that_writes_nothing_lower()
    {
        // As the remark and the settings page say: on a Quasar set to write only errors, a note would otherwise be lost.
        var errorsOnly = new ListLogger { Least = LogLevel.Error };

        MonitorDebugLogs.On = false;
        MonitorLogging.Wrap(errorsOnly).LogNote("{RequestedBy} asked Monitor to {What}.", "Sam", "audit 3 patched methods on Main for 10 s");

        Assert.Equal([LogLevel.Error], errorsOnly.Levels);
    }

    [Fact]
    public async Task A_run_that_cant_be_saved_names_the_server_and_says_monitor_not_quasar()
    {
        var servers = new ScriptedServers();
        servers.Servers.Add(new MonitorServer("node", "Main", "cluster/slot-1"));
        var settings = new MonitorSettings(_directory);
        var lines = new ListLogger();
        var runs = new MonitorRuns(servers, _directory, settings, new NoLifetime(), MonitorLogging.Wrap(lines)) { PollEvery = TimeSpan.FromMilliseconds(1) };

        string serverFolder = Path.Combine(_directory, StateFiles.FolderFor("cluster/slot-1"));
        Directory.CreateDirectory(serverFolder);
        StateFiles.Write(Path.Combine(serverFolder, "runs"), "in the way");

        MonitorDebugLogs.On = false;
        await runs.StartAsync(servers.Servers[0], new RunStartRequest(), CancellationToken.None, "Sam");

        for (int i = 0; i < 2000 && runs.Running("cluster/slot-1"); i++)
            await Task.Delay(5);

        Assert.Contains(lines.Lines, line => line.StartsWith("Monitor could not save a run for Main.", StringComparison.Ordinal));
        Assert.DoesNotContain(lines.Lines, line => line.Contains("cluster/slot-1", StringComparison.Ordinal));
        Assert.DoesNotContain(lines.Lines, line => line.Contains("Quasar", StringComparison.Ordinal));
    }

    [Fact]
    public void A_look_inside_or_audit_from_the_page_names_who_asked_with_debug_logs_off()
    {
        var lines = new ListLogger { Least = LogLevel.Warning };
        var requests = new MonitorRequestLog(MonitorLogging.Wrap(lines));

        MonitorDebugLogs.On = false;
        requests.Note("Sam", "audit 3 patched methods on Main for 10 s");

        Assert.Equal(["Sam asked Monitor to audit 3 patched methods on Main for 10 s."], lines.Lines);
        Assert.NotEqual(LogLevel.Error, Assert.Single(lines.Levels));
    }

    [Fact]
    public async Task A_run_that_cant_be_saved_is_an_error_written_with_debug_logs_off()
    {
        var servers = new ScriptedServers();
        var settings = new MonitorSettings(_directory);
        var lines = new ListLogger();
        var runs = new MonitorRuns(servers, _directory, settings, new NoLifetime(), MonitorLogging.Wrap(lines)) { PollEvery = TimeSpan.FromMilliseconds(1) };
        var server = new MonitorServer("node", "Main", "server-1");

        // A file where the runs folder goes makes the save fail, as a full or locked disk would.
        string serverFolder = Path.Combine(_directory, StateFiles.FolderFor("server-1"));
        Directory.CreateDirectory(serverFolder);
        StateFiles.Write(Path.Combine(serverFolder, "runs"), "in the way");

        MonitorDebugLogs.On = false;
        await runs.StartAsync(server, new RunStartRequest(), CancellationToken.None, "Sam");

        for (int i = 0; i < 2000 && runs.Running("server-1"); i++)
            await Task.Delay(5);

        Assert.Contains(lines.Lines, line => line.StartsWith("Monitor could not save a run for server-1.", StringComparison.Ordinal));
        Assert.Contains(LogLevel.Error, lines.Levels);
    }

    [Fact]
    public void Templates_take_escaped_braces_and_formats_the_way_Microsofts_logging_does()
    {
        Assert.Equal("{literal} 1", MonitorLogText.Fill("{{literal}} {X}", [1]));
        Assert.Equal("1.50 ms", MonitorLogText.Fill("{X:0.00} ms", [1.5d]));
        Assert.Equal("[   ab]", MonitorLogText.Fill("[{X,5}]", ["ab"]));
        Assert.Equal(["X", "Y"], MonitorLogText.Names("{{not}} {X:0.0} and {Y,5}"));
    }

    private sealed class ListLogger : ILogger
    {
        /// <summary>The lowest level this host writes, as a host's minimum level would set it.</summary>
        public LogLevel Least { get; init; } = LogLevel.Trace;

        public List<string> Lines { get; } = [];

        public List<LogLevel> Levels { get; } = [];

        public List<IReadOnlyList<KeyValuePair<string, object?>>> Values { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= Least;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            Lines.Add(formatter(state, exception));
            Levels.Add(logLevel);

            if (state is IReadOnlyList<KeyValuePair<string, object?>> values)
                Values.Add(values);
        }
    }

    private sealed class ListLoggers : ILoggerFactory
    {
        public List<string> Categories { get; } = [];

        public ListLogger Logger { get; } = new();

        public ILogger CreateLogger(string categoryName)
        {
            Categories.Add(categoryName);
            return Logger;
        }

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }
    }
}
