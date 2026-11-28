using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch.Tests;

/// <summary>One server that never answers, for tests that only need the services built.</summary>
internal sealed class NoServers : IMonitorServers
{
    private readonly List<MonitorServer> _servers = [new MonitorServer("local", "Test", "local")];

    public IReadOnlyList<MonitorServer> Connected() => _servers;

    public Task<RuntimeInfoResponse> RuntimeInfoAsync(string serverId, CancellationToken cancellationToken) => Never<RuntimeInfoResponse>();

    public Task<byte[]> PullHistoryAsync(string serverId, HistoryPullRequest request, CancellationToken cancellationToken) => Never<byte[]>();

    public Task<IdentityResponse> LookUpAsync(string serverId, IdentityRequest request, CancellationToken cancellationToken) => Never<IdentityResponse>();

    public Task<RunStartResponse> StartRunAsync(string serverId, RunStartRequest request, CancellationToken cancellationToken) => Never<RunStartResponse>();

    public Task<RunResultResponse> RunResultAsync(string serverId, RunResultRequest request, CancellationToken cancellationToken) => Never<RunResultResponse>();

    public Task<IncidentResultResponse> IncidentResultAsync(string serverId, IncidentResultRequest request, CancellationToken cancellationToken) => Never<IncidentResultResponse>();

    public Task<TriggerSetResponse> SetTriggersAsync(string serverId, TriggerSettings settings, CancellationToken cancellationToken) => Never<TriggerSetResponse>();

    public Task<DrillRootsResponse> DrillRootsAsync(string serverId, DrillRootsRequest request, CancellationToken cancellationToken) => Never<DrillRootsResponse>();

    public Task<DrillStartResponse> StartDrillAsync(string serverId, DrillStartRequest request, CancellationToken cancellationToken) => Never<DrillStartResponse>();

    public Task<DrillResultResponse> DrillResultAsync(string serverId, DrillResultRequest request, CancellationToken cancellationToken) => Never<DrillResultResponse>();

    public Task<PatchListResponse> ListPatchesAsync(string serverId, PatchListRequest request, CancellationToken cancellationToken) => Never<PatchListResponse>();

    public Task<AuditStartResponse> StartAuditAsync(string serverId, AuditStartRequest request, CancellationToken cancellationToken) => Never<AuditStartResponse>();

    public Task<AuditResultResponse> AuditResultAsync(string serverId, AuditResultRequest request, CancellationToken cancellationToken) => Never<AuditResultResponse>();

    private static Task<T> Never<T>() => Task.FromException<T>(new InvalidOperationException("No server in this test."));
}

/// <summary>A folder of its own for one test, deleted after.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Path);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "monitor-torch-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A file still open from a test that failed. The temp folder is cleaned up later.
        }
        catch (UnauthorizedAccessException)
        {
            // The same.
        }
    }
}
