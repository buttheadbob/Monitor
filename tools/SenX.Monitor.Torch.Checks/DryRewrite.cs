using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SenX.Monitor.Magnetar.Patching;
using Torch.Managers.PatchManager;
using Torch.Managers.PatchManager.MSIL;

namespace SenX.Monitor.Torch.Checks;

/// <summary>
/// The Torch build's offline check. With Torch's own IL reader it rewrites every caller in memory and counts the sites
/// that really changed, which finds a table entry that matches but won't fit, and a rewrite that would still lose a
/// leave. Nothing is emitted, patched or run. PatchCheck loads Torch and the game and calls <see cref="Run"/>:
///
/// <code>PatchCheck host --torch TorchFolder --assembly SenX.Monitor.Torch.Checks.dll --entry SenX.Monitor.Torch.Checks.DryRewrite.Run</code>
///
/// Torch's fingerprints, and the leaves and catches Torch rebuilds badly, are PatchCheck's own <c>check</c> and
/// <c>lock</c> with <c>--torch</c>.
/// </summary>
public static class DryRewrite
{
    /// <summary>The exit code: 0 when every site would be rewritten as expected, 1 otherwise.</summary>
    public static int Run()
    {
        List<CallerSpec> table = TargetTable.Build();
        List<SiteResult> sites = PatchEngine.Evaluate(table);
        int problems = 0;
        int asExpected = 0;
        int targets = 0;

        foreach (CallerSpec caller in table)
        {
            if (caller.Method == null)
            {
                Console.WriteLine("Missing method: " + caller.Id);
                problems++;
                continue;
            }

            if (TorchIl.HasSiblingCatches(caller.Method))
            {
                Console.WriteLine("Several catches on one try, which Torch rebuilds nested: " + caller.Id);
                problems++;
            }

            Dictionary<CallTarget, int> rewritten = Rewrite(caller, out List<MsilInstruction> output);

            if (TorchIl.LostLeaves(output).Count > 0)
            {
                Console.WriteLine("A rewrite still loses a leave: " + caller.Id);
                problems++;
            }

            foreach (CallTarget target in caller.Targets)
            {
                rewritten.TryGetValue(target, out int done);
                targets++;

                if (done == target.Expected)
                    asExpected++;
                else
                {
                    Console.WriteLine("Would rewrite " + done.ToString(CultureInfo.InvariantCulture) + " of " + target.Expected.ToString(CultureInfo.InvariantCulture) + ": " + caller.Id + " -> " + target.Name);
                    problems++;
                }
            }
        }

        foreach (IGrouping<SiteState, SiteResult> group in sites.GroupBy(site => site.State))
            Console.WriteLine(group.Key + ": " + group.Count().ToString(CultureInfo.InvariantCulture));

        Console.WriteLine("Callers " + table.Count.ToString(CultureInfo.InvariantCulture) + ", sites " + sites.Count.ToString(CultureInfo.InvariantCulture)
                          + ", rewritten as expected " + asExpected.ToString(CultureInfo.InvariantCulture) + " of " + targets.ToString(CultureInfo.InvariantCulture)
                          + ", problems " + problems.ToString(CultureInfo.InvariantCulture) + ".");

        return problems == 0 ? 0 : 1;
    }

    private static Dictionary<CallTarget, int> Rewrite(CallerSpec caller, out List<MsilInstruction> output)
    {
        var rewritten = new Dictionary<CallTarget, int>();
        int nextLocal = 1000;

        output = MsilRewriter.Rewrite(PatchUtilities.ReadInstructions(caller.Method!), caller.Targets, _ => new MsilLocal(nextLocal++), rewritten);
        return rewritten;
    }
}
