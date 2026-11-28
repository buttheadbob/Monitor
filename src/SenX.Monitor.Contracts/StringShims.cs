#nullable enable
#if !NETCOREAPP
using System;
using System.Text;

namespace SenX.Monitor.Contracts;

// netstandard2.0 has no Replace that takes a comparison. Replacing always compares ordinally here, which is the only
// comparison Monitor asks for, so the call sites can say Ordinal on every runtime.
internal static class StringShims
{
    public static string Replace(this string text, string oldValue, string? newValue, StringComparison comparison) =>
        comparison == StringComparison.Ordinal
            ? new StringBuilder(text).Replace(oldValue, newValue).ToString()
            : throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "Only ordinal replacement is available here.");
}
#endif
