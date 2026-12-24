using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Quasar.Ui;

namespace PreviewHost;

/// <summary>Quasar's dialogs live in Quasar itself. Monitor's pages only ask yes or no, so here the browser's own box asks it.</summary>
internal sealed class PreviewDialogs(IJSRuntime js) : IQuasarDialogService
{
    public async Task<bool?> ShowMessageBoxAsync(string title, string message, string yesText = "OK", string? noText = null, string? cancelText = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default) =>
        await js.InvokeAsync<bool>("confirm", cancellationToken, title + "\n\n" + message) ? true : null;

    public IQuasarDialogReference Show<TComponent>(string? title = null, QuasarDialogParameters? parameters = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default)
        where TComponent : IComponent => throw Missing();

    public IQuasarDialogReference Show(Type componentType, string? title = null, QuasarDialogParameters? parameters = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default) => throw Missing();

    public Task<IQuasarDialogReference> ShowAsync<TComponent>(string? title = null, QuasarDialogParameters? parameters = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default)
        where TComponent : IComponent => throw Missing();

    public Task<IQuasarDialogReference> ShowAsync(Type componentType, string? title = null, QuasarDialogParameters? parameters = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default) => throw Missing();

    private static NotSupportedException Missing() => new("The preview only shows yes or no questions.");
}
