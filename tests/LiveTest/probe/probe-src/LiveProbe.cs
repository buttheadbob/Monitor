using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using PluginSdk.Commands;
using Sandbox.Game.Entities;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Plugins;
using VRage.Utils;

[assembly: AssemblyVersion("0.1.0.1")]

namespace SenX.Monitor.LiveProbe;

/// <summary>
/// For the Monitor live test only. The test server has no game client, and Monitor's !monitor mine and !monitor test answer
/// only a player who is in the game, so this puts one player in the game and runs those commands as that player.
/// It uses the game's own calls to make the player and Magnetar's own command runner to ask, so Monitor is exercised as it is for a real player.
/// </summary>
public sealed class LiveProbePlugin : IPlugin
{
    internal static FrameCost Cost { get; } = new();

    public void Init(object gameInstance) => ServerCommands.Register(Assembly.GetExecutingAssembly(), typeof(ProbeCommands));

    public void Update() => Cost.Spend();

    public void Dispose()
    {
        // Nothing is held. The server ends with the test.
    }
}

/// <summary>Costs the server a set time in every frame, until it is set back to 0. It is how the test gives a plugin a cost to find.</summary>
internal sealed class FrameCost
{
    public double Milliseconds { get; set; }

    public void Spend()
    {
        if (Milliseconds <= 0d)
            return;

        long end = Stopwatch.GetTimestamp() + (long)(Milliseconds * Stopwatch.Frequency / 1000.0);

        while (Stopwatch.GetTimestamp() < end)
            Thread.SpinWait(20);
    }
}

/// <summary>Keeps what the test player is sent, until its next command.</summary>
internal sealed class Collector : ICommandResponder
{
    private readonly object _gate = new();
    private readonly List<string> _lines = [];

    public void Send(in CommandReply reply, in CommandCaller caller)
    {
        if (!reply.HasContent)
            return;

        lock (_gate)
            _lines.Add(reply.Text);
    }

    public void Clear()
    {
        lock (_gate)
            _lines.Clear();
    }

    public string Dump(string head)
    {
        lock (_gate)
            return head + ", " + _lines.Count.ToString(CultureInfo.InvariantCulture) + " message(s)\n" + string.Join("\n---\n", _lines);
    }
}

/// <summary>The player the test acts as. Each !probe player makes a new one, so a run starts with none of the waits that Monitor holds for the one before it.</summary>
internal sealed class TestPlayer
{
    private const ulong FirstSteamId = 76561198000000001UL;

    private int _made;

    public ulong Steam { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public long Identity { get; private set; }

    public Collector Sent { get; } = new();

    /// <summary>Makes the next player. True when the game has it.</summary>
    public bool Make()
    {
        _made++;
        Steam = FirstSteamId + (ulong)_made;
        Name = "Probe Pilot " + _made.ToString(CultureInfo.InvariantCulture);

        MyIdentity identity = Sync.Players.CreateNewIdentity(Name);
        MyPlayer made = Sync.Players.CreateNewPlayer(identity, new MyNetworkClient(Steam, Name), Name, true);
        Identity = identity.IdentityId;
        return made != null;
    }

    public MyCubeGrid[] Grids() =>
        MyEntities.GetEntities().OfType<MyCubeGrid>().Where(grid => Identity != 0L && grid.BigOwners.Contains(Identity)).OrderBy(grid => grid.EntityId).ToArray();
}

[CommandRoot("probe", "Live probe", "Test helper")]
public sealed class ProbeCommands : CommandModule
{
    private static readonly TestPlayer s_player = new();

    [Command("player", "Puts a test player in the game and gives that player some grids")]
    [Permission(MyPromoteLevel.Admin)]
    public string Player(int grids = 3)
    {
        try
        {
            var text = new StringBuilder();

            bool made = s_player.Make();
            text.Append("player made: identity ").Append(s_player.Identity.ToString(CultureInfo.InvariantCulture)).Append(", in the game: ").Append(made).AppendLine();

            bool known = MySession.Static.Players.TryGetPlayerBySteamId(s_player.Steam, out MyPlayer found);
            text.Append("the game finds the player by Steam id: ").Append(known).Append(", same identity: ").Append(found?.Identity?.IdentityId == s_player.Identity).AppendLine();

            // Grids with a programmable block cost something, so the player's list has numbers worth reading.
            IEnumerable<MyCubeGrid> pick = MyEntities.GetEntities().OfType<MyCubeGrid>()
                .Where(grid => !grid.Closed && grid.Physics != null && grid.CubeBlocks.Any(block => block.FatBlock?.GetType().Name == "MyProgrammableBlock"))
                .OrderBy(grid => grid.EntityId)
                .Take(grids);

            foreach (MyCubeGrid grid in pick)
                grid.ChangeGridOwner(s_player.Identity, MyOwnershipShareModeEnum.All);

            MyCubeGrid[] own = s_player.Grids();
            text.Append("grids owned: ").Append(own.Length.ToString(CultureInfo.InvariantCulture)).AppendLine();

            foreach (MyCubeGrid grid in own)
                text.Append("grid: ").AppendLine(grid.DisplayName);

            return text.ToString();
        }
        catch (Exception exception)
        {
            MyLog.Default.WriteLine(exception);
            return "probe player failed: " + exception;
        }
    }

    [Command("as", "Runs a command as the test player, and says what came back at once")]
    [Permission(MyPromoteLevel.Admin)]
    public string As(params string[] words)
    {
        if (s_player.Identity == 0L)
            return "Make the player first: !probe player";

        s_player.Sent.Clear();

        var caller = new CommandCaller(s_player.Steam, s_player.Identity, s_player.Name, MyPromoteLevel.None);
        string line = "!" + string.Concat(words.Select((word, index) => index == 0 ? word : " " + word));
        bool ran = ServerCommands.Execute(line, caller, s_player.Sent);

        return s_player.Sent.Dump("ran: " + ran);
    }

    [Command("burn", "Makes this plugin cost the server N ms in every frame, so there is a plugin to find. 0 stops it")]
    [Permission(MyPromoteLevel.Admin)]
    public string Burn(double milliseconds = 2d)
    {
        LiveProbePlugin.Cost.Milliseconds = Math.Max(0d, Math.Min(milliseconds, 12d));
        return LiveProbePlugin.Cost.Milliseconds > 0d
            ? "The example plugin now costs " + LiveProbePlugin.Cost.Milliseconds.ToString("0.0", CultureInfo.InvariantCulture) + " ms in every frame."
            : "The example plugin costs nothing.";
    }

    [Command("replies", "Everything the test player has been sent since its last command")]
    [Permission(MyPromoteLevel.Admin)]
    public string Replies() => s_player.Sent.Dump("replies");
}
