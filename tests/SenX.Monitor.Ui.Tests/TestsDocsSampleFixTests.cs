using ApiConsumer.Browser;
using AngleSharp.Dom;
using Bunit;
using Microsoft.JSInterop;
using Xunit;

namespace SenX.Monitor.Ui.Tests;

/// <summary>Plugin authors copy the sample page, so it has to get over a request that fails.</summary>
public sealed class TestsDocsSampleFixTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_sample_page_can_be_used_again_after_a_request_fails(bool cancelled)
    {
        PageScript script = new PageScript()
            .On<NoInput>(SampleOperations.Servers, _ => new SampleServers(true, [new SampleServer("s", "Main", 1d)]))
            .On<SampleAsk>(SampleOperations.Grids, _ => throw (cancelled ? new TaskCanceledException() : new JSException("403")));
        await using var drawn = new DrawnPage(script);
        using IRenderedComponent<SamplePage> page = drawn.Draw<SamplePage>(_ => { });

        await page.Find("li button").ClickAsync();

        Assert.Contains("That didn't work.", page.Find(".quasar-inline-notice, [role=status], [role=alert]").TextContent, StringComparison.Ordinal);
        Assert.All(page.FindAll("li button"), button => Assert.False(button.HasAttribute("disabled")));
    }
}
