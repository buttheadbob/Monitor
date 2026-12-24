using ApiConsumer.Browser;
using Microsoft.Extensions.DependencyInjection;
using SenX.Monitor.Api;

namespace ApiConsumer;

/// <summary>Everything that names a type of Monitor's. Only used once <see cref="ApiConsumerPlugin"/> has seen that Monitor is there.</summary>
internal static class MonitorReads
{
    public static SampleServers Servers(IServiceProvider services)
    {
        IMonitorApi monitor = services.GetRequiredService<IMonitorApi>();
        return new SampleServers(true, monitor.Servers().Select(server => new SampleServer(server.Id, server.Name, monitor.Latest(server.Id)?.Frame.SimSpeed)).ToList());
    }

    public static Task<SampleReply> GridsAsync(IServiceProvider services, string server, CancellationToken cancellationToken) =>
        AskAsync(
            services,
            new MonitorRequest
            {
                Server = server,
                Source = MonitorSource.History,
                Lists = [MonitorList.Grids],
                From = DateTime.UtcNow.AddHours(-1),
                To = DateTime.UtcNow,
            },
            cancellationToken);

    // The API can't see who's asking, so it's told. Quasar has already checked that they may.
    public static Task<SampleReply> MeasureAsync(IServiceProvider services, string server, string? reader, CancellationToken cancellationToken) =>
        AskAsync(
            services,
            new MonitorRequest
            {
                Server = server,
                Source = MonitorSource.Run,
                Lists = [MonitorList.Grids],
                Seconds = 10,
                RequestedBy = "Monitor API sample, for " + reader,
            },
            cancellationToken);

    private static async Task<SampleReply> AskAsync(IServiceProvider services, MonitorRequest request, CancellationToken cancellationToken)
    {
        MonitorReply reply = await services.GetRequiredService<IMonitorApi>().RequestAsync(request, cancellationToken);
        return new SampleReply(
            reply.State + ", " + reply.Accuracy + ". " + reply.Message,
            reply.Lists.SelectMany(list => list.Rows).Select(row => new SampleRow(row.Name, row.MainMs + row.WorkerMs)).ToList());
    }
}
