using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SenX.Monitor.Magnetar.Patching;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>
/// tools/patch-sites.json is Monitor's patch table as PatchCheck reads it, which checks the sites against a game build
/// after an update. It must never fall behind <see cref="TargetTable.Build"/>: the same callers by id, the same sites
/// with the same counts, and both builds' fingerprints the same as the generated files.
/// </summary>
public sealed class PatchSitesTests
{
    private static readonly string[] s_assemblies = ["Sandbox.Game", "VRage.Game", "VRage"];

    private static async Task<string> ReadAsync(string name)
    {
        using var reader = new StreamReader(Path.Combine(AppContext.BaseDirectory, name));
        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }

    private static async Task<JArray> CallersAsync() => (JArray)JObject.Parse(await ReadAsync("patch-sites.json").ConfigureAwait(false))["callers"]!;

    // PatchCheck's id rule: "Type::Method/Parameters", and for a lambda "Type::Outer/FirstSiteMethod" from lambdaIn.
    private static string IdOf(JToken caller)
    {
        if (caller["id"] is { } id)
            return (string)id!;

        if (caller["lambdaIn"] is JObject outer)
            return (string)outer["type"]! + "::" + (string)outer["method"]! + "/" + (string)caller["sites"]![0]!["method"]!;

        return (string)caller["type"]! + "::" + (string)caller["method"]! + "/" + ((int)caller["parameters"]!).ToString(CultureInfo.InvariantCulture);
    }

    // A site as both sides can say it: the second parameter's type name picks an overload, as parameterTypes[1] does.
    private static string SiteOf(string type, string method, int parameters, string? second, int expected) =>
        type + "::" + method + "/" + parameters.ToString(CultureInfo.InvariantCulture) + (second == null ? string.Empty : "(" + second + ")")
        + " x" + expected.ToString(CultureInfo.InvariantCulture);

    private static string SiteOf(JToken site)
    {
        JToken? second = site["parameterTypes"] is JArray types && types.Count > 1 ? types[1] : null;
        return SiteOf((string)site["type"]!, (string)site["method"]!, (int)site["parameters"]!, second?.Type == JTokenType.String ? (string)second! : null, (int)site["expected"]!);
    }

    private static List<string> Sorted(IEnumerable<string> items)
    {
        var list = items.ToList();
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    // The generated file's lines read ["caller id"] = "fingerprint",.
    private static async Task<Dictionary<string, string>> TorchFingerprintsAsync()
    {
        var known = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string line in (await ReadAsync("TorchFingerprints.txt").ConfigureAwait(false)).Split('\n'))
        {
            string text = line.Trim();
            int split = text.IndexOf("\"] = \"", StringComparison.Ordinal);

            if (!text.StartsWith("[\"", StringComparison.Ordinal) || split < 0)
                continue;

            known[text.Substring(2, split - 2)] = text.Substring(split + 6).TrimEnd(',', '"');
        }

        return known;
    }

    private static List<string> Pairs(IEnumerable<KeyValuePair<string, string>> pairs) => Sorted(pairs.Select(pair => pair.Key + " = " + pair.Value));

    [Fact]
    public async Task The_json_has_the_same_callers_as_the_table()
    {
        List<string> table = Sorted(TargetTable.Build().Select(caller => caller.Id));
        List<string> json = Sorted((await CallersAsync()).Select(IdOf));

        Assert.Equal(table, json, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Each_caller_has_the_same_sites_and_counts_as_the_table()
    {
        Dictionary<string, JToken> json = (await CallersAsync()).ToDictionary(IdOf, caller => caller, StringComparer.Ordinal);

        foreach (CallerSpec caller in TargetTable.Build())
        {
            List<string> expected = Sorted(caller.Targets.Select(target => SiteOf(target.Type, target.Method, target.Parameters, target.SecondParameter, target.Expected)));
            List<string> actual = Sorted(json[caller.Id]["sites"]!.Select(SiteOf));

            Assert.True(expected.SequenceEqual(actual, StringComparer.Ordinal), caller.Id + ": the table has " + string.Join(", ", expected) + " and the json has " + string.Join(", ", actual) + ".");
        }
    }

    [Fact]
    public async Task Every_caller_names_its_assembly()
    {
        foreach (JToken caller in await CallersAsync())
            Assert.Contains((string)(caller["assembly"] ?? caller["lambdaIn"]!["assembly"])!, s_assemblies, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_harmony_fingerprints_are_the_magnetar_builds()
    {
        List<string> json = Pairs((await CallersAsync()).Select(caller => new KeyValuePair<string, string>(IdOf(caller), (string)caller["fingerprint"]!["harmony"]!)));

        Assert.Equal(Pairs(Fingerprints.Known), json, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_torch_fingerprints_are_the_torch_builds()
    {
        List<string> json = Pairs((await CallersAsync()).Select(caller => new KeyValuePair<string, string>(IdOf(caller), (string)caller["fingerprint"]!["torch"]!)));
        Dictionary<string, string> torch = await TorchFingerprintsAsync();

        Assert.Equal(54, torch.Count);
        Assert.Equal(Pairs(torch), json, StringComparer.Ordinal);
    }
}
