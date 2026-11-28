using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>A test of something only a file system with owners and modes has. Elsewhere it is skipped, and says why.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class UnixOnlyFactAttribute : FactAttribute
{
    public UnixOnlyFactAttribute()
    {
        if (OperatingSystem.IsWindows())
            Skip = "This needs a file system with owners and modes, such as Linux's.";
    }
}
