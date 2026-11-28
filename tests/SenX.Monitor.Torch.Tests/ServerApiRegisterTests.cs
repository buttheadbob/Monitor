using SenX.Monitor.Api;
using SenX.Monitor.Services;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

/// <summary>Torch plugins find Monitor through <see cref="MonitorServerApi"/>, which is one per process.</summary>
[Collection(nameof(OnePerProcess))]
public class ServerApiRegisterTests
{
    [Fact]
    public void A_Monitor_whose_registration_was_refused_cant_unregister_the_running_one()
    {
        IMonitorServerApi? before = MonitorServerApi.Current;
        using var firstFolder = new TempFolder();
        using var secondFolder = new TempFolder();
        using var first = new MonitorServices(new NoServers(), firstFolder.Path);
        using var second = new MonitorServices(new NoServers(), secondFolder.Path);
        MonitorTools running = first.Api.ToolsFor("local");
        MonitorTools refused = second.Api.ToolsFor("local");

        try
        {
            MonitorServerApi.Register(null);
            MonitorServerApi.Register(running);
            MonitorServerApi.Register(refused);
            Assert.Same(running, MonitorServerApi.Current);

            MonitorServerApi.Unregister(refused);
            Assert.Same(running, MonitorServerApi.Current);

            MonitorServerApi.Unregister(running);
            Assert.Null(MonitorServerApi.Current);
        }
        finally
        {
            MonitorServerApi.Register(null);

            if (before != null)
                MonitorServerApi.Register(before);
        }
    }
}
