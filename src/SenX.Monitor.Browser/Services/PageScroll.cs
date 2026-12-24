using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace SenX.Monitor.Browser.Services;

internal static class PageScroll
{
    /// <summary>Brings a part of the page into view, for details that open below what was clicked.</summary>
    public static async Task ToAsync(IJSRuntime js, ElementReference part)
    {
        try
        {
            await js.InvokeVoidAsync("HTMLElement.prototype.scrollIntoView.call", part, new { behavior = "smooth", block = "start" });
        }
        catch (JSException)
        {
            // It's still there, just not scrolled to.
        }
    }
}
