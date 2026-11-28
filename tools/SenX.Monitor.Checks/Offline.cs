using System;
using System.Linq;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Patching;

namespace SenX.Monitor.Checks;

/// <summary>
/// Monitor's own offline checks against a game build, with no server running. PatchCheck loads the game's DLLs from
/// the folder it's given and calls <see cref="Run"/>, so nothing here loads code from a folder. The site check and the
/// fingerprints are PatchCheck's own <c>check</c> and <c>lock</c>.
///
/// <code>PatchCheck host --game DedicatedServer64 --assembly SenX.Monitor.Checks.dll --entry SenX.Monitor.Checks.Offline.Run -- --apply</code>
///
///   --apply      really patches every method, proving the rewritten IL compiles, and checks a takeover is seen
///   --commands   sends the chat commands through the real SDK, and runs one measurement
///   --physics    times clusters on real Havok, through the real game code and patches
/// </summary>
public static class Offline
{
    private const string Usage = "Give one of --apply, --commands or --physics.";

    /// <summary>The exit code: 0 when every check passed, 1 when one failed, 2 when nothing was asked for.</summary>
    public static int Run(string gameFolder, string[] args)
    {
        MonitorCore.Initialize();

        if (args.Contains("--commands"))
            return CommandCheck.Run();

        if (args.Contains("--physics"))
            return PhysicsCheck.Run(gameFolder);

        if (args.Contains("--apply"))
            return Apply();

        Console.WriteLine(Usage);
        return 2;
    }

    private static int Apply()
    {
        PatchEngine.Apply();

        int patched = PatchEngine.Results.Count(result => result.Patched > 0);
        Console.WriteLine(FormattableString.Invariant($"Applied in {PatchEngine.LoadMilliseconds:0} ms: {PatchEngine.PatchedMethods} methods patched, {patched} of {PatchEngine.Results.Count} sites rewritten."));

        foreach (SiteResult result in PatchEngine.Results.Where(result => result.Patched == 0 || result.Patched != result.Target.Expected))
            Console.WriteLine(FormattableString.Invariant($"  Not as expected: {result.Target.Name} in {result.Caller}, rewrote {result.Patched} of {result.Target.Expected}"));

        bool followed = TakeoverCheck.Run();

        PatchEngine.Remove();
        Console.WriteLine("Removed all patches.");

        // After shutdown a plugin's own transpiler on one of these methods has taken nothing.
        if (PatchEngine.Results.Any(result => result.State == SiteState.TakenOver))
            followed = false;

        return patched == PatchEngine.Results.Count && followed ? 0 : 1;
    }
}
