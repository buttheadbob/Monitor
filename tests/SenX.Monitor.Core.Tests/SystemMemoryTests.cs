#if GAME_SYSTEM_MEMORY
using System;
using Xunit;

namespace SenX.Monitor.Core.Tests;

/// <summary>
/// The .NET Framework run uses the System.Memory the game ships (see the project file), so every Span path in Core, such
/// as HistoryWriter, Census and DeltaCodec, is tested on what Torch and the dedicated server load. This proves the run
/// really got it, rather than a newer copy the test host redirected to.
/// </summary>
public sealed class SystemMemoryTests
{
    [Fact]
    public void The_net48_run_uses_the_system_memory_the_game_ships()
    {
        Assert.Equal(new Version(4, 0, 1, 2), typeof(Span<byte>).Assembly.GetName().Version);
    }
}
#endif
