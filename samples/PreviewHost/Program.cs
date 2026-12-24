using System.Reflection;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using PreviewHost;
using PreviewHost.Components;
using Quasar.Plugin.Abstractions;
using Quasar.Plugin.Abstractions.Manifests;
using Quasar.Ui;
using SenX.Monitor.Browser.Pages;
using SenX.Monitor.Quasar;
using SenX.Monitor.Services;

var builder = WebApplication.CreateBuilder(args);

// Only Development gets this by itself, and without it the projects' own files, Monitor's among them, are missing.
builder.WebHost.UseStaticWebAssets();

// Everything here is open to whoever can reach it, so unless an address is given it listens on this computer only.
if (string.IsNullOrEmpty(builder.Configuration["urls"]) && string.IsNullOrEmpty(builder.Configuration["http_ports"]))
    builder.WebHost.UseUrls("http://127.0.0.1:5188");

string data = Path.Combine(Path.GetTempPath(), "monitor-preview");

var monitor = new MonitorQuasarPlugin();
var context = new QuasarPluginContext
{
    Manifest = new QuasarPluginManifest { Id = monitor.Id, DisplayName = monitor.DisplayName, Version = "0", EntryAssembly = "", EntryType = "", ProjectPath = "" },
    InstallDirectory = data,
    PluginDirectory = data,
    CacheDirectory = data,
    Configuration = builder.Configuration,
    Environment = builder.Environment,
};

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// The plugin as Quasar sets it up, then a simulated server in place of the one that needs Quasar. That one is taken out, because the
// host checks at start that every service can be made.
monitor.ConfigureServices(builder.Services, context);
builder.Services.RemoveAll<IMonitorServers>();
builder.Services.AddSingleton<IMonitorServers, SimulatedServers>();
builder.Services.AddScoped<IQuasarDialogService, PreviewDialogs>();

// Quasar defines these. Here everything is allowed, because there's nothing to protect.
builder.Services.AddAuthorizationCore(options =>
{
    foreach (string policy in new[] { MonitorPolicies.View, MonitorPolicies.Control, MonitorPolicies.Settings, MonitorPolicies.Discord })
        options.AddPolicy(policy, allowed => allowed.RequireAssertion(_ => true));
});
builder.Services.AddSingleton<AuthenticationStateProvider, PreviewAuthentication>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStaticFiles();

// Monitor's own files, at the address Quasar serves them from.
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PrefixedFiles(app.Environment.WebRootFileProvider, "_content/SenX.Monitor"),
    RequestPath = "/_quasar/plugins/" + monitor.Id,
});

string? quasar = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(item => item.Key == "QuasarFiles")?.Value;

if (Directory.Exists(quasar))
    app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(quasar), RequestPath = "/quasar" });

app.UseAntiforgery();

app.MapMonitorApi(policy: null);
app.MapPreviewOperations();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(MonitorPage).Assembly);

await app.RunAsync();
