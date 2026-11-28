using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using PluginSdk.Commands;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar;
using VRage.Game.ModAPI;

namespace SenX.Monitor.Checks;

/// <summary>
/// Sends Monitor's chat commands through the real SDK dispatcher, with the game's real DLLs loaded,
/// and runs one measurement from start to finish. There is no game session, so it covers routing,
/// options, mode changes and report formatting, but not live game data.
/// </summary>
internal static class CommandCheck
{
    private const long GridId = 4242L;
    private const long Owner = 77L;

    private static readonly List<string> s_failures = new();
    private static List<string> s_replies = new();
    // Set by Run before any command is sent.
    private static CommandDispatcher? s_dispatcher;

    private sealed class Responder : ICommandResponder
    {
        public void Send(in CommandReply reply, in CommandCaller caller)
        {
            s_replies.Add(reply.Text);
            Console.WriteLine("  > " + reply.Text);
        }
    }

    public static int Run()
    {
        var registry = new CommandRegistry();
        registry.RegisterModule(typeof(MonitorCommands), "senx.monitor");
        s_dispatcher = new CommandDispatcher(registry, (message, exception) => s_failures.Add(message + ": " + exception));

        CheckBeforeDetailStarts();
        StartDetail();
        CheckToggles();
        CheckMeasuringRun();
        CheckHistoryPull();

        Console.WriteLine();
        foreach (string failure in s_failures)
            Console.WriteLine("FAILED: " + failure);

        Console.WriteLine(s_failures.Count == 0 ? "All command checks passed." : s_failures.Count.ToString(CultureInfo.InvariantCulture) + " command checks failed.");
        return s_failures.Count == 0 ? 0 : 1;
    }

    private static void CheckBeforeDetailStarts()
    {
        Expect("!monitor", "grids");
        Expect("!monitor grids", "Detail starts 30 seconds");
        Expect("!monitor everything on", "Detail starts 30 seconds");
        Expect("!monitor sim", "waiting for the game");
        Expect("!monitor net", "waiting for the game");
        Expect("!monitor grids --nonsense", "Unknown option");
        Expect("!monitor rpcs --grid=1", "can't be limited");
        Expect("!monitor grids --secs=0", "--secs must be");
        Expect("!monitor grids --inspect=0", "only work with !monitor physics");
        Expect("!monitor physics --inspect=0", "Run !monitor physics or !monitor diagnose first");
        Expect("!monitor physics --takeme=0", "Run !monitor physics or !monitor diagnose first");
        Expect("!monitor physics --takeme=done", "Your Monitor GPS markers are removed");
        Expect("!monitor frames --top=abc", "only takes --secs");
    }

    private static void StartDetail()
    {
        ThreadBlocks.Initialize(DetailLayout.Default(4));
        ThreadBlocks.BindMainThread();

        var sites = new List<int>();
        for (int site = Site.First; site <= Site.Last; site++)
            sites.Add(site);

        DetailController.Configure(sites);
        DetailController.SetMode(DetailMode.Grouped);
        Capture.Inline = true;
    }

    private static void CheckToggles()
    {
        Expect("!monitor everything on", "Everything is on");
        ExpectMode(DetailMode.Everything);
        Expect("!monitor everything off", "Everything is off");
        ExpectMode(DetailMode.Grouped);
        Expect("!monitor detail everything", "Detail is everything");
        ExpectMode(DetailMode.Everything);
        Expect("!monitor detail off", "Detail is off");
        ExpectMode(DetailMode.Off);
        Expect("!monitor detail grouped", "Detail is grouped");
        ExpectMode(DetailMode.Grouped);
        Expect("!monitor everything maybe", "not a valid");
        Expect("!monitor detail sideways", "Use grouped, everything or off.");
        ExpectMode(DetailMode.Grouped);
    }

    private static void CheckMeasuringRun()
    {
        Expect("!monitor grids --secs=5 --top=3", "Measuring grids for 5 s");
        Expect("!monitor blocks", "run is going");

        var record = new FrameRecord { BusyUnits = 100_000U };

        Step(ref record, CaptureState.Measuring);
        Check("every site is timed during a run", Gates.Read(Site.SessionBefore) == 0 && Gates.Read(Site.EntityBefore10) == 0);

        // The id is unknown to the game here, which is also how a grid removed during a run looks.
        ref EntitySlot slot = ref Recorder.AddEntity(Site.EntityBefore, Phase.Before, GridId, Clock.Frequency / 100L, 0, out _);
        slot.GridId = GridId;
        slot.OwnerId = Owner;

        for (int i = 0; i < 60; i++)
            Capture.OnFrame(ref record, true, false);

        Capture.ExpireForTests();
        Step(ref record, CaptureState.Idle);

        s_replies = new List<string>();
        Console.WriteLine("(run finished)");
        Capture.Deliver();

        Check("the report names the row", s_replies.Exists(reply => reply.IndexOf("(removed grid 4242)", StringComparison.Ordinal) >= 0));
        Check("the report gives the frame", s_replies.Exists(reply => reply.IndexOf("Measured", StringComparison.Ordinal) >= 0));
        Check("the report states its cost", s_replies.Exists(reply => reply.IndexOf("Timing cost", StringComparison.Ordinal) >= 0));
        ExpectMode(DetailMode.Grouped);
        Check("grouped gates are back", Gates.Read(Site.EntityBefore10) == Gates.Closed || Gates.Read(Site.SessionBefore) == Gates.Closed);

        // Nothing is patched here, so this also proves a run still works when cluster timing has to stay off.
        Expect("!monitor physics --secs=5", "Measuring physics clusters for 5 s");
        Check("cluster timing stays closed when it isn't safe", !ClusterTurns.Open);

        Step(ref record, CaptureState.Measuring);
        Check("cluster timing stays closed during that run", !ClusterTurns.Open);
        Capture.ExpireForTests();
        Step(ref record, CaptureState.Idle);

        s_replies = new List<string>();
        Console.WriteLine("(run finished)");
        Capture.Deliver();

        Check("the report says why clusters weren't timed", s_replies.Exists(reply => reply.IndexOf("Clusters weren't timed, because", StringComparison.Ordinal) >= 0));
    }

    private static void CheckHistoryPull()
    {
        Console.WriteLine("history.pull through the real plugin");

        FrameEngine.Start();
        HistoryWriter.StartedUtcTicks = DateTime.UtcNow.Ticks;
        long from = FrameEngine.Rollups.Head;

        for (int second = 0; second < 3; second++)
        {
            TreeCounters.Calls![Scope.Components] = 1L;
            FrameEngine.OnFrameEnd(Clock.Now());
            FrameEngine.CommitSecondNow();
        }

        // Through the plugin's own routing, and the payload it sends, read without waiting on a task.
        string request = JsonConvert.SerializeObject(new HistoryPullRequest { FromRollup = from });
        Check("history.pull is answered at once", QuasarBridge.AnswerAsync(MonitorProtocol.HistoryPullOperation, request).Status == TaskStatus.RanToCompletion);
        string payload = QuasarBridge.PackHistory(request);

        // Quasar's channel reads the payload as JSON straight into a byte array.
        byte[] bytes = JsonConvert.DeserializeObject<byte[]>(payload)!;
        HistoryBatch? batch = HistoryReader.Read(bytes);

        Console.WriteLine(FormattableString.Invariant($"  {bytes.Length} bytes for {batch?.Rollups.Count} rows"));
        Check("the batch reads back", batch != null);
        Check("it holds the 3 seconds", batch?.Rollups.Count == 3 && batch.RollupFirst == from);

        string? unknown = RefusedWith("no.such.operation", null);
        Check("an unknown operation is refused", unknown?.IndexOf("no.such.operation", StringComparison.Ordinal) >= 0);
        Check("a broken request is refused, and says nothing of why", RefusedWith(MonitorProtocol.HistoryPullOperation, "{ not json") != null);
    }

    // A refusal is thrown inside the plugin's async method, so its task has already failed when the call returns.
    private static string? RefusedWith(string operation, string? payload)
    {
        Task<string> answer = QuasarBridge.AnswerAsync(operation, payload);
        Exception? error = answer.IsFaulted ? answer.Exception!.GetBaseException() : null;
        return error is NotSupportedException or InvalidOperationException ? error.Message : null;
    }

    private static void Step(ref FrameRecord record, CaptureState until)
    {
        for (int i = 0; i < 32 && Capture.State != until; i++)
            Capture.OnFrame(ref record, true, false);

        Check("the run reached " + until, Capture.State == until);
    }

    private static void Expect(string line, string reply)
    {
        Console.WriteLine(line);
        s_replies = new List<string>();

        var caller = new CommandCaller(1UL, 1L, "Checks", MyPromoteLevel.Owner);
        CommandDispatcher dispatcher = s_dispatcher ?? throw new InvalidOperationException("Run sets up the dispatcher before any command is sent.");
        bool handled = dispatcher.Handle(line, caller, new Responder());

        Check("handled: " + line, handled);
        Check(line + " replies '" + reply + "'", s_replies.Exists(text => text.IndexOf(reply, StringComparison.OrdinalIgnoreCase) >= 0));
    }

    private static void ExpectMode(DetailMode mode) =>
        Check("mode is " + mode, DetailController.Mode == mode);

    private static void Check(string name, bool passed)
    {
        if (!passed)
            s_failures.Add(name);
    }
}
