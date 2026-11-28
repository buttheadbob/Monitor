#nullable enable
using System.Runtime.CompilerServices;

namespace SenX.Monitor.Core;

/// <summary>
/// Flag tests for Monitor's own flag enums. Enum.HasFlag boxes on .NET Framework 4.8, which Magnetar Legacy and Torch
/// run on, so per-frame code can't use it. These compare the numbers instead and allocate nothing on either runtime.
/// </summary>
public static class EnumFlags
{
    /// <summary>True when <paramref name="value"/> has any bit of <paramref name="flag"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Has(this FrameFlags value, FrameFlags flag) => ((uint)value & (uint)flag) != 0U;

    /// <summary>True when <paramref name="value"/> has any bit of <paramref name="flag"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Has(this RollupFlags value, RollupFlags flag) => ((uint)value & (uint)flag) != 0U;

    /// <summary>True when <paramref name="value"/> has any bit of <paramref name="flag"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Has(this CaptureOptions value, CaptureOptions flag) => ((uint)value & (uint)flag) != 0U;
}
