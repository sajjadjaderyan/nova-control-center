using Dashboard.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.SignalR;

namespace Dashboard.Application;
public sealed class SensorBroadcaster(IMetricRegistry registry, Microsoft.AspNetCore.SignalR.IHubContext<SensorHub> hub, ILogger<SensorBroadcaster> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) { using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1)); while (await timer.WaitForNextTickAsync(stoppingToken)) { try { var state=await registry.GetHardwareStateAsync(stoppingToken); if(state is not null) await hub.Clients.All.SendAsync("sensorUpdate", state.Snapshot, stoppingToken); } catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { } catch (Exception ex) { log.LogWarning(ex, "Sensor broadcast failed"); } } }
}
public sealed class SensorHub : Microsoft.AspNetCore.SignalR.Hub { }
public static class DashboardDefaults
{
 public static DashboardSettings Settings => new(false, false, "Amsterdam", new[]{new WidgetDefinition("clock","Clock",true,"utility"),new WidgetDefinition("weather","Weather",true,"utility"),new WidgetDefinition("cpu","CPU",true,"hardware"),new WidgetDefinition("gpu","GPU",true,"hardware"),new WidgetDefinition("memory","Memory",true,"hardware"),new WidgetDefinition("storage","Storage",true,"hardware"),new WidgetDefinition("network","Network",true,"hardware"),new WidgetDefinition("calendar","Calendar",true,"utility"),new WidgetDefinition("notes","Notes",true,"utility"),new WidgetDefinition("jellyfin","Jellyfin",true,"services"),new WidgetDefinition("power","Power controls",true,"system")});
}
