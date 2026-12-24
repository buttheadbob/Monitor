using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Quasar.Ui;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// Draws a component as a browser would, so Quasar's tables have their rows and a test can click. <see cref="PageBench"/>
/// is for the rest: it is lighter, and lets a test hold an answer back.
/// </summary>
internal sealed class DrawnPage : IAsyncDisposable
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private readonly BunitContext _context = new();

    public DrawnPage(PageScript script, PageDialogs? dialogs = null)
    {
        _context.Services.AddSingleton<IJSRuntime>(script);
        _context.Services.AddSingleton<IQuasarDialogService>(dialogs ?? new PageDialogs());

        // Last, because asking for the renderer closes the list of services.
        _context.Renderer.SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
    }

    public IRenderedComponent<T> Draw<T>(Action<ComponentParameterCollectionBuilder<T>> parameters) where T : IComponent => _context.Render(parameters);

    /// <summary>Waits until something is so on the page.</summary>
    public static Task UntilAsync<T>(IRenderedComponent<T> page, Func<bool> so) where T : IComponent => page.WaitForStateAsync(so, s_limit);

    /// <summary>Each row of the table with this label, once it has any: every cell in order, with the title of its column.</summary>
    public static async Task<List<(string Column, string Text)[]>> RowsAsync<T>(IRenderedComponent<T> page, string label) where T : IComponent
    {
        string rows = "table[aria-label='" + label + "'] tbody tr";
        await page.WaitForStateAsync(() => page.FindAll(rows + " td").Count > 0, s_limit);

        return page.FindAll(rows).Select(row => row.QuerySelectorAll("td").Select(cell => (cell.GetAttribute("data-label") ?? string.Empty, Words(cell))).ToArray()).ToList();
    }

    // As a reader sees it: the spaces and line breaks of the markup aren't on the page.
    private static string Words(IElement cell) => string.Join(' ', cell.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public ValueTask DisposeAsync() => _context.DisposeAsync();
}
