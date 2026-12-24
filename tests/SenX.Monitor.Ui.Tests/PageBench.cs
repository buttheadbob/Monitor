using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Quasar.Ui;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// Draws one of the pages' components with no browser, and draws it again with other parameters as a page would. A table's
/// rows aren't in the result: Quasar's table adds them once a browser has drawn it. <see cref="DrawnPage"/> has them.
/// </summary>
internal sealed class PageBench : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly HtmlRenderer _renderer;
    private HtmlRootComponent _root;

    /// <param name="address">Where the browser is, for a page that reads its address.</param>
    /// <param name="answer">What the reader answers every question a page asks.</param>
    public PageBench(PageScript script, string address = "http://localhost/monitor", bool? answer = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IJSRuntime>(script);
        services.AddSingleton<NavigationManager>(new TestNavigation(address));
        services.AddSupplyValueFromQueryProvider();
        services.AddSingleton(new HostHandle());
        services.AddSingleton<IQuasarDialogService>(new PageDialogs(answer));
        _provider = services.BuildServiceProvider();
        _renderer = new HtmlRenderer(_provider, NullLoggerFactory.Instance);
        Script = script;
    }

    public PageScript Script { get; }

    public static async Task<string> DrawOnceAsync<T>(PageScript script, params (string Name, object? Value)[] parameters) where T : IComponent
    {
        await using var bench = new PageBench(script);
        return await bench.DrawAsync<T>(parameters);
    }

    /// <summary>The component's HTML once it has nothing left to wait for.</summary>
    public async Task<string> DrawAsync<T>(params (string Name, object? Value)[] parameters) where T : IComponent
    {
        await StartAsync<T>(parameters);
        return await HtmlAsync();
    }

    /// <summary>Draws it without waiting for what it asked for.</summary>
    public Task BeginAsync<T>(params (string Name, object? Value)[] parameters) where T : IComponent =>
        _renderer.Dispatcher.InvokeAsync(() => { _root = _renderer.BeginRenderingComponent(typeof(Host), Of<T>(parameters)); });

    private Task StartAsync<T>((string Name, object? Value)[] parameters) where T : IComponent =>
        _renderer.Dispatcher.InvokeAsync(async () => { _root = await _renderer.RenderComponentAsync(typeof(Host), Of<T>(parameters)); });

    /// <summary>Changes these parameters, leaves the others, and draws again.</summary>
    public Task ChangeAsync(params (string Name, object? Value)[] parameters) =>
        _renderer.Dispatcher.InvokeAsync(() => TheHost.Change(parameters));

    /// <summary>Runs on the page's own thread, with the component drawn.</summary>
    public Task<TResult> OnPageAsync<T, TResult>(Func<T, TResult> work) where T : class, IComponent =>
        _renderer.Dispatcher.InvokeAsync(() => work((T)TheHost.Drawn!));

    /// <summary>The same for work that takes time, once it has ended.</summary>
    public Task OnPageAsync<T>(Func<T, Task> work) where T : class, IComponent =>
        _renderer.Dispatcher.InvokeAsync(() => work((T)TheHost.Drawn!));

    /// <summary>Starts work on the page's own thread and leaves it going.</summary>
    public async Task<StartedWork> StartOnPageAsync<T>(Func<T, Task> work) where T : class, IComponent
    {
        Task going = Task.CompletedTask;
        await _renderer.Dispatcher.InvokeAsync(() => { going = work((T)TheHost.Drawn!); });
        return new StartedWork(going);
    }

    public Task<string> HtmlAsync() => _renderer.Dispatcher.InvokeAsync(() => _root.ToHtmlString());

    public async Task<string> HtmlWithAsync(string text)
    {
        string html = await HtmlAsync();

        for (int tries = 0; tries < 1200 && !html.Contains(text, StringComparison.Ordinal); tries++)
        {
            await Task.Delay(25);
            html = await HtmlAsync();
        }

        return html;
    }

    public async ValueTask DisposeAsync()
    {
        await _renderer.DisposeAsync();
        await _provider.DisposeAsync();
    }

    /// <summary>Goes to another address, as a link or the browser's Back button would.</summary>
    public Task GoToAsync(string address) => _renderer.Dispatcher.InvokeAsync(() => Navigation.NavigateTo(address));

    public string Address => Navigation.Uri;

    private NavigationManager Navigation => _provider.GetRequiredService<NavigationManager>();

    private Host TheHost => _provider.GetRequiredService<HostHandle>().Host!;

    private static ParameterView Of<T>((string Name, object? Value)[] parameters) =>
        ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(Host.Type)] = typeof(T), [nameof(Host.First)] = parameters });

    private sealed class HostHandle
    {
        public Host? Host { get; set; }
    }

    private sealed class Host : ComponentBase
    {
        private readonly Dictionary<string, object?> _parameters = new(StringComparer.Ordinal);

        [Inject] public HostHandle Handle { get; set; } = default!;

        [Parameter] public Type Type { get; set; } = typeof(object);

        [Parameter] public (string Name, object? Value)[] First { get; set; } = [];

        public object? Drawn { get; private set; }

        protected override void OnInitialized()
        {
            Handle.Host = this;
            Put(First);
        }

        public void Change((string Name, object? Value)[] parameters)
        {
            Put(parameters);
            StateHasChanged();
        }

        private void Put((string Name, object? Value)[] parameters)
        {
            foreach ((string name, object? value) in parameters)
                _parameters[name] = value;
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent(0, Type);
            foreach ((string name, object? value) in _parameters)
                builder.AddAttribute(1, name, value);

            builder.AddComponentReferenceCapture(2, drawn => Drawn = drawn);
            builder.CloseComponent();
        }
    }

    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation(string address) => Initialize("http://localhost/", address);

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            Uri = ToAbsoluteUri(uri).ToString();
            NotifyLocationChanged(isInterceptedLink: false);
        }
    }
}

/// <summary>Work a page has begun and a test ends later.</summary>
internal sealed class StartedWork(Task going)
{
    public Task EndAsync() => going.WaitAsync(SlowAnswer.Longest);
}

/// <summary>An answer a test gives when it wants to. One that never comes fails the test, and doesn't hang it.</summary>
internal static class SlowAnswer
{
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(2);

    public static Task<object?> ComesAsync(this TaskCompletionSource<object?> answer) => answer.Task.WaitAsync(Longest);
}

/// <summary>Quasar's dialogs, with a reader who always gives the same answer: true for yes, and null for Cancel, Close or Escape.</summary>
internal sealed class PageDialogs(bool? answer = null) : IQuasarDialogService
{
    public List<(string Title, string Message)> Asked { get; } = [];

    public Task<bool?> ShowMessageBoxAsync(string title, string message, string yesText = "OK", string? noText = null, string? cancelText = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default)
    {
        Asked.Add((title, message));
        return Task.FromResult(answer);
    }

    public IQuasarDialogReference Show<TComponent>(string? title = null, QuasarDialogParameters? parameters = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default)
        where TComponent : IComponent => throw new NotSupportedException();

    public IQuasarDialogReference Show(Type componentType, string? title = null, QuasarDialogParameters? parameters = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IQuasarDialogReference> ShowAsync<TComponent>(string? title = null, QuasarDialogParameters? parameters = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default)
        where TComponent : IComponent => throw new NotSupportedException();

    public Task<IQuasarDialogReference> ShowAsync(Type componentType, string? title = null, QuasarDialogParameters? parameters = null, QuasarDialogOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

/// <summary>The browser's side of a page: answers what it asks Quasar for as JSON, and fails what no test set an answer for.</summary>
internal sealed class PageScript : IJSRuntime
{
    private static readonly JsonSerializerOptions s_wire = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, Func<object, Task<object?>>> _answers = new(StringComparer.Ordinal);

    public List<(string Operation, object Request)> Asked { get; } = [];

    /// <summary>Fails everything that isn't a request to Quasar too, as a browser that blocks scripts would.</summary>
    public bool Broken { get; init; }

    public int Count(string operation) => Asked.Count(asked => asked.Operation == operation);

    public PageScript On<TRequest>(string operation, Func<TRequest, object?> answer) =>
        OnLater<TRequest>(operation, request => Task.FromResult(answer(request)));

    public PageScript OnLater<TRequest>(string operation, Func<TRequest, Task<object?>> answer)
    {
        _answers[operation] = request => answer((TRequest)request);
        return this;
    }

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

    public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
    {
        if (identifier != "quasarSdk.request")
        {
            if (Broken)
                throw new JSException("Blocked.");

            return typeof(TValue) == typeof(IJSObjectReference) ? (TValue)(object)new QuietModule() : default!;
        }

        string operation = (string)args![1]!;
        Asked.Add((operation, args[2]!));

        if (!_answers.TryGetValue(operation, out Func<object, Task<object?>>? answer))
            throw new JSException("503");

        return JsonSerializer.Deserialize<TValue>(JsonSerializer.Serialize(await answer(args[2]!), s_wire), s_wire)!;
    }

    // One of the page's own scripts, such as the charts', which has nothing to do here.
    private sealed class QuietModule : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
