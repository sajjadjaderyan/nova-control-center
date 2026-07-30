using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Dashboard.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NovaHardwareMonitor;

public static class Program
{
    public static Task Main(string[] args) => Host.CreateDefaultBuilder(args).UseWindowsService(o => o.ServiceName = HardwareMonitoringProtocol.ServiceName).ConfigureServices((context, services) => { services.AddSingleton<WddmGpuReader>();
        services.AddSingleton<LibreHardwareMonitorBackend>();
        services.AddSingleton<OpenHardwareMonitorBackend>();
        services.AddSingleton<SystemIdentityReader>();
        services.AddSingleton<SystemMemoryReader>();
        services.AddSingleton<IHardwareSensorBackend>(sp => string.Equals(context.Configuration["Hardware:Provider"], "LibreHardwareMonitor", StringComparison.OrdinalIgnoreCase) ? sp.GetRequiredService<LibreHardwareMonitorBackend>() : sp.GetRequiredService<OpenHardwareMonitorBackend>());
        services.AddSingleton<OpenHardwareMonitorReader>();
        services.AddHostedService<PipeServer>(); }).Build().RunAsync();
}

internal sealed class PipeServer(IHardwareSensorBackend sensors, OpenHardwareMonitorReader openHardware, SystemIdentityReader identity, SystemMemoryReader memoryReader, ILogger<PipeServer> log) : BackgroundService
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        sensors.TryInitialize();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var pipe = CreatePipe();
                await pipe.WaitForConnectionAsync(stoppingToken);
                var requestBytes = await ReadFrameAsync(pipe, stoppingToken);
                var request = JsonSerializer.Deserialize<HardwareMonitorRequest>(requestBytes, Json);
                HardwareMonitorResponse response;
                if (request?.ApiVersion != HardwareMonitoringProtocol.ApiVersion)
                    response = new(HardwareMonitoringProtocol.ApiVersion, false, "Hardware API version mismatch.", null);
                else if (request.Operation == "compare")
                {
                    var current = ReadCurrent();
                    var comparison = openHardware.Compare(new(current.Cpu.Temperature, current.Cpu.Power, current.Gpu.Usage, current.Gpu.Temperature, current.Gpu.Power));
                    var currentMetrics = BuildState(current, sensors.Id).Metrics.ToDictionary(x => x.Key, x => x.Value.Value, StringComparer.OrdinalIgnoreCase);
                    comparison = comparison with { CurrentMetrics = currentMetrics };
                    response = new(HardwareMonitoringProtocol.ApiVersion, true, null, null, comparison);
                }
                else if (request.Operation != "snapshot")
                    response = new(HardwareMonitoringProtocol.ApiVersion, false, "Unsupported operation.", null);
                else if (!sensors.IsReady)
                    response = new(HardwareMonitoringProtocol.ApiVersion, false, "Hardware sensor provider failed to initialize.", null);
                else
                    response = new(HardwareMonitoringProtocol.ApiVersion, true, null, BuildState(ReadCurrent(), sensors.Id));
                await WriteFrameAsync(pipe, JsonSerializer.SerializeToUtf8Bytes(response, Json), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogWarning(ex, "Hardware monitor IPC request failed"); }
        }
    }
    SensorSnapshot ReadCurrent() { var snapshot=sensors.Read(); snapshot=memoryReader.Enrich(snapshot); return snapshot with { System=identity.Enrich(snapshot.System) }; }
    const int MaxFrameBytes = 4 * 1024 * 1024;
    static async Task WriteFrameAsync(Stream stream, byte[] payload, CancellationToken ct) { if(payload.Length>MaxFrameBytes) throw new InvalidDataException("IPC response is too large."); await stream.WriteAsync(BitConverter.GetBytes(payload.Length),ct); await stream.WriteAsync(payload,ct); await stream.FlushAsync(ct); }
    static async Task<byte[]> ReadFrameAsync(Stream stream, CancellationToken ct) { var header=await ReadExactAsync(stream,4,ct); var length=BitConverter.ToInt32(header,0); if(length<0||length>MaxFrameBytes) throw new InvalidDataException("IPC request frame is invalid."); return await ReadExactAsync(stream,length,ct); }
    static async Task<byte[]> ReadExactAsync(Stream stream,int length,CancellationToken ct) { var buffer=new byte[length]; var offset=0; while(offset<length){var read=await stream.ReadAsync(buffer.AsMemory(offset,length-offset),ct);if(read==0)throw new EndOfStreamException("IPC client closed the connection.");offset+=read;}return buffer; }
    static HardwareState BuildState(SensorSnapshot s, string source)
    {
        var t = s.Timestamp;
        var metrics = new Dictionary<string, MetricValue>(StringComparer.OrdinalIgnoreCase)
        {
            ["cpu.usage"] = new("cpu.usage", s.Cpu.Usage, "%", "CPU", source, t),
            ["cpu.temperature"] = new("cpu.temperature", s.Cpu.Temperature, "°C", "CPU", source, t),
            ["cpu.frequency"] = new("cpu.frequency", s.Cpu.Frequency * 1_000_000, "Hz", "CPU", source, t),
            ["cpu.power"] = new("cpu.power", s.Cpu.Power, "W", "CPU", source, t),
            ["memory.used"] = new("memory.used", s.Memory.Used * 1_073_741_824, "B", "Memory", "Windows", t),
            ["memory.available"] = new("memory.available", s.Memory.Available * 1_073_741_824, "B", "Memory", "Windows", t),
            ["memory.total"] = new("memory.total", s.Memory.Total * 1_073_741_824, "B", "Memory", "Windows", t),
            ["memory.usage"] = new("memory.usage", s.Memory.Usage, "%", "Memory", "Windows", t),
            ["memory.frequency"] = new("memory.frequency", s.Memory.Frequency * 1_000_000, "Hz", "Memory", "WMI", t),
            ["gpu.usage"] = new("gpu.usage", s.Gpu.Usage, "%", "GPU", source, t),
            ["gpu.temperature"] = new("gpu.temperature", s.Gpu.Temperature, "°C", "GPU", source, t),
            ["gpu.power"] = new("gpu.power", s.Gpu.Power, "W", "GPU", source, t),
            ["gpu.vram.used"] = new("gpu.vram.used", s.Gpu.VramUsed * 1_048_576, "B", "GPU", source, t),
            ["gpu.vram.total"] = new("gpu.vram.total", s.Gpu.VramTotal * 1_048_576, "B", "GPU", source, t),
            ["system.uptime"] = new("system.uptime", s.System.Uptime.TotalSeconds, "s", "System", "Windows", t)
        };
        foreach (var fan in s.Fans)
        {
            var key = fan.Name.ToLowerInvariant().Replace(" ", ".").Replace("/", ".");
            metrics[$"fan.{key}.speed"] = new($"fan.{key}.speed", fan.Rpm, "RPM", "Fan", source, t);
        }
        foreach (var activity in s.DiskActivity)
        {
            metrics["disk.total.activity"] = new("disk.total.activity", activity.TotalActivity, "%", "Disk", source, t);
            metrics["disk.read.activity"] = new("disk.read.activity", activity.ReadActivity, "%", "Disk", source, t);
            metrics["disk.write.activity"] = new("disk.write.activity", activity.WriteActivity, "%", "Disk", source, t);
            if (activity.ReadRate is not null) metrics["disk.read.rate"] = new("disk.read.rate", activity.ReadRate, "B/s", "Disk", source, t);
            if (activity.WriteRate is not null) metrics["disk.write.rate"] = new("disk.write.rate", activity.WriteRate, "B/s", "Disk", source, t);
            break;
        }
        foreach (var drive in s.Drives)
        {
            var key = drive.Name.TrimEnd(':', '\\', '/').Replace('\\', '_').Replace('/', '_');
            metrics[$"disk.{key}.usage"] = new($"disk.{key}.usage", drive.Usage, "%", "Disk", "Windows", t);
            metrics[$"disk.{key}.free"] = new($"disk.{key}.free", drive.Free, "bytes", "Disk", "Windows", t);
        }
        foreach (var missing in new[] { "cpu.temperature", "cpu.frequency", "cpu.power", "memory.frequency" })
            if (!metrics.TryGetValue(missing, out var metric) || metric.Value is null || metric.Value <= 0) metrics.Remove(missing);
        if (!s.Gpu.TemperatureAvailable) metrics.Remove("gpu.temperature");
        if (!s.Gpu.PowerAvailable) metrics.Remove("gpu.power");
        if (!s.Gpu.VramTotalAvailable) metrics.Remove("gpu.vram.total");
        if (!s.Gpu.VramUsedAvailable) metrics.Remove("gpu.vram.used");
        return new HardwareState(s, metrics);
    }

    static NamedPipeServerStream CreatePipe()
    {
        // The service runs as LocalSystem, while Nova runs as the interactive user.
        // The default pipe ACL therefore rejects the dashboard with ERROR_ACCESS_DENIED.
        var security = new PipeSecurity();
        var users = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
        security.AddAccessRule(new PipeAccessRule(users, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            HardwareMonitoringProtocol.PipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            0,
            0,
            security);
    }
}
