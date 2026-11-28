using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using PluginSdk.Commands;
using Sandbox.Game.Entities;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Plugins;

namespace SenX.Monitor.LiveProbe;

/// <summary>
/// For the Monitor live test only. The test server has no game client, and Monitor's !monitor mine and !monitor test answer
/// only a player who is in the game, so this puts one player in the game and runs those commands as that player.
/// It uses the game's own calls to make the player and Magnetar's own command runner to ask, so Monitor is exercised as it is for a real player.
/// </summary>
public sealed class LiveProbePlugin : IPlugin
{
    public void Init(object gameInstance) => ServerCommands.Register(Assembly.GetExecutingAssembly(), typeof(ProbeCommands));

    // Costs the server this many milliseconds in every frame, until it is set back to 0. It is how the test gives a plugin a cost to find.
    internal static double BurnMilliseconds;

    private static double s_sink;

    public void Update()
    {
        double milliseconds = BurnMilliseconds;

        if (milliseconds <= 0d)
            return;

        long end = Stopwatch.GetTimestamp() + (long)(milliseconds * Stopwatch.Frequency / 1000.0);
        double total = 0d;

        while (Stopwatch.GetTimestamp() < end)
            total += Math.Sqrt(total + 2d);

        s_sink = total;
    }

    public void Dispose()
    {
    }
}

internal sealed class Collector : ICommandResponder
{
    public static readonly List<string> Lines = new();

    public void Send(in CommandReply reply, in CommandCaller caller)
    {
        if (!reply.HasContent)
            return;

        lock (Lines)
            Lines.Add(reply.Text);
    }
}

[CommandRoot("probe", "Live probe", "Test helper")]
public sealed class ProbeCommands : CommandModule
{
    private const ulong FirstSteamId = 76561198000000001UL;

    // Each !probe player makes a new player, so a run starts with none of the waits that Monitor holds for the one before it.
    private static int s_made;
    private static ulong s_steam;
    private static string s_name = string.Empty;
    private static long s_identity;

    private static MyCubeGrid[] OwnGrids() =>
        MyEntities.GetEntities().OfType<MyCubeGrid>().Where(grid => s_identity != 0L && grid.BigOwners.Contains(s_identity)).OrderBy(grid => grid.EntityId).ToArray();

    [Command("player", "Puts a test player in the game and gives that player some grids")]
    [Permission(MyPromoteLevel.Admin)]
    public string Player(int grids = 3)
    {
        try
        {
            var text = new StringBuilder();

            s_made++;
            s_steam = FirstSteamId + (ulong)s_made;
            s_name = "Probe Pilot " + s_made.ToString(CultureInfo.InvariantCulture);

            MyIdentity identity = Sync.Players.CreateNewIdentity(s_name);
            var client = new MyNetworkClient(s_steam, s_name);
            MyPlayer made = Sync.Players.CreateNewPlayer(identity, client, s_name, true);

            s_identity = identity.IdentityId;
            text.AppendLine("player made: identity " + s_identity.ToString(CultureInfo.InvariantCulture) + ", in the game: " + (made != null));

            MyPlayer found = null;
            bool known = MySession.Static.Players.TryGetPlayerBySteamId(s_steam, out found);
            text.AppendLine("the game finds the player by Steam id: " + known + ", same identity: " + (found?.Identity?.IdentityId == s_identity));

            // Grids with a programmable block cost something, so the player's list has numbers worth reading.
            IEnumerable<MyCubeGrid> pick = MyEntities.GetEntities().OfType<MyCubeGrid>()
                .Where(grid => !grid.Closed && grid.Physics != null && grid.CubeBlocks.Any(block => block.FatBlock?.GetType().Name == "MyProgrammableBlock"))
                .OrderBy(grid => grid.EntityId)
                .Take(grids);

            foreach (MyCubeGrid grid in pick)
                grid.ChangeGridOwner(s_identity, MyOwnershipShareModeEnum.All);

            MyCubeGrid[] own = OwnGrids();
            text.AppendLine("grids owned: " + own.Length.ToString(CultureInfo.InvariantCulture));

            foreach (MyCubeGrid grid in own)
                text.AppendLine("grid: " + grid.DisplayName);

            return text.ToString();
        }
        catch (Exception exception)
        {
            return "probe player failed: " + exception;
        }
    }

    [Command("as", "Runs a command as the test player, and says what came back at once")]
    [Permission(MyPromoteLevel.Admin)]
    public string As(params string[] words)
    {
        if (s_identity == 0L)
            return "Make the player first: !probe player";

        lock (Collector.Lines)
            Collector.Lines.Clear();

        var caller = new CommandCaller(s_steam, s_identity, s_name, MyPromoteLevel.None);
        string line = "!" + string.Join(" ", words);
        bool ran = ServerCommands.Execute(line, caller, new Collector());

        return Dump("ran: " + ran);
    }

    [Command("burn", "Makes this plugin cost the server N ms in every frame, so there is a plugin to find. 0 stops it")]
    [Permission(MyPromoteLevel.Admin)]
    public string Burn(double milliseconds = 2d)
    {
        LiveProbePlugin.BurnMilliseconds = Math.Max(0d, Math.Min(milliseconds, 12d));
        return LiveProbePlugin.BurnMilliseconds > 0d
            ? "The example plugin now costs " + LiveProbePlugin.BurnMilliseconds.ToString("0.0", CultureInfo.InvariantCulture) + " ms in every frame."
            : "The example plugin costs nothing.";
    }

    [Command("replies", "Everything the test player has been sent since its last command")]
    [Permission(MyPromoteLevel.Admin)]
    public string Replies() => Dump("replies");

    private static string Dump(string head)
    {
        lock (Collector.Lines)
            return head + ", " + Collector.Lines.Count.ToString(CultureInfo.InvariantCulture) + " message(s)\n" + string.Join("\n---\n", Collector.Lines);
    }
}
