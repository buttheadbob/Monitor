using System.Globalization;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// A test that needs the machine's own culture and time zone data. Where the runtime has none, such as with invariant
/// globalization or on an image with no zone database, it is skipped and says why, rather than failing for a reason that
/// isn't in Monitor. Name what it needs as "culture:de-DE" or "zone:Europe/Berlin".
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class NeedsLocaleDataFactAttribute : FactAttribute
{
    public NeedsLocaleDataFactAttribute(params string[] needs)
    {
        Skip = LocaleData.Missing(needs);
    }
}

internal static class LocaleData
{
    private const string CulturePrefix = "culture:";
    private const string ZonePrefix = "zone:";

    public static string? Missing(IEnumerable<string> needs)
    {
        foreach (string need in needs)
        {
            if (need.StartsWith(CulturePrefix, StringComparison.Ordinal) && !HasCulture(need.Substring(CulturePrefix.Length)))
                return $"This machine has no culture data for {need.AsSpan(CulturePrefix.Length)} (invariant globalization?).";

            if (need.StartsWith(ZonePrefix, StringComparison.Ordinal) && !HasZone(need.Substring(ZonePrefix.Length)))
                return $"This machine has no time zone data for {need.AsSpan(ZonePrefix.Length)}.";
        }

        return null;
    }

    private static bool HasCulture(string name)
    {
        try
        {
            return CultureInfo.GetCultureInfo(name).Name.Length > 0;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    private static bool HasZone(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id) != null;
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }
}
