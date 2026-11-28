using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

// A plugin names itself in a request, and the name goes to the log, to a saved run and to the page's "Started by".
public sealed class RequesterLabelTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("MyPlugin", "MyPlugin")]
    [InlineData("  padded  ", "padded")]
    [InlineData("two\r\nlines", "two  lines")]
    [InlineData("tab\there", "tab here")]
    public void A_requesters_label_is_one_line(string? given, string expected)
    {
        Assert.Equal(expected, ApiTopics.Label(given));
    }

    [Fact]
    public void A_long_label_is_cut_short()
    {
        string label = ApiTopics.Label(new string('x', 500));

        Assert.Equal(64, label.Length);
    }
}
