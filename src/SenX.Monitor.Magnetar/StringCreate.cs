#nullable enable
#if NETFRAMEWORK
using System;

namespace SenX.Monitor.Magnetar;

/// <summary>
/// .NET 10's <see cref="string"/>.Create(IFormatProvider, interpolated string) for the .NET Framework builds, so report text
/// is written the same way on both. .NET 10 uses its own, which formats without the extra FormattableString.
/// </summary>
internal static class StringCreate
{
    extension(string)
    {
        /// <summary>The text with every value formatted for <paramref name="provider"/>.</summary>
        public static string Create(IFormatProvider provider, FormattableString text) => text.ToString(provider);
    }
}
#endif
