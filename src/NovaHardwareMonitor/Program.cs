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
    public static Task Main(string[] args) => Host.CreateDefaultBuilder(args).UseWindowsService(o => o.ServiceName = HardwareMonitoringProtocol.ServiceName).ConfigureServices(services => { services.AddSingleton<HardwareSensorProvider>(); services.AddHostedService<PipeServer>(); }).Build().RunAsync();
}

internal sealed class PipeServer(HardwareSensorProvider sensors, ILogger<PipeServer> log) : BackgroundService
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var pipe = CreatePipe();
                await pipe.WaitForConnectionAsync(stoppingToken);
                var requestBytes = await ReadFrameAsync(pipe, stoppingToken);
                var request = JsonSerializer.Deserialize<HardwareMonitorRequest>(requestBytes, Json);
                var response = request?.ApiVersion != HardwareMonitoringProtocol.ApiVersion
                    ? new HardwareMonitorResponse(HardwareMonitoringProtocol.ApiVersion, false, "Hardware API version mismatch.", null)
                    : request.Operation != "snapshot"
                        ? new HardwareMonitorResponse(HardwareMonitoringProtocol.ApiVersion, false, "Unsupported operation.", null)
                        : !sensors.IsReady
                            ? new HardwareMonitorResponse(HardwareMonitoringProtocol.ApiVersion, false, "Hardware sensor provider failed to initialize.", null)
                            : new HardwareMonitorResponse(HardwareMonitoringProtocol.ApiVersion, true, null, BuildState(sensors.Read()));
                await WriteFrameAsync(pipe, JsonSerializer.SerializeToUtf8Bytes(response, Json), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogWarning(ex, "Hardware monitor IPC request failed"); }
        }
    }
    const int MaxFrameBytes = 4 * 1024 * 1024;
    static async Task WriteFrameAsync(Stream stream, byte[] payload, CancellationToken ct) { if(payload.Length>MaxFrameBytes) throw new InvalidDataException("IPC response is too large."); await stream.WriteAsync(BitConverter.GetBytes(payload.Length),ct); await stream.WriteAsync(payload,ct); await stream.FlushAsync(ct); }
    static async Task<byte[]> ReadFrameAsync(Stream stream, CancellationToken ct) { var header=await ReadExactAsync(stream,4,ct); var length=BitConverter.ToInt32(header,0); if(length<0||length>MaxFrameBytes) throw new InvalidDataException("IPC request frame is invalid."); return await ReadExactAsync(stream,length,ct); }
    static async Task<byte[]> ReadExactAsync(Stream stream,int length,CancellationToken ct) { var buffer=new byte[length]; var offset=0; while(offset<length){var read=await stream.ReadAsync(buffer.AsMemory(offset,length-offset),ct);if(read==0)throw new EndOfStreamException("IPC client closed the connection.");offset+=read;}return buffer; }
    static HardwareState BuildState(SensorSnapshot s)
    {
        var t = s.Timestamp;
        var metrics = new Dictionary<string, MetricValue>(StringComparer.OrdinalIgnoreCase)
        {
            ["cpu.usage"] = new("cpu.usage", s.Cpu.Usage, "%", "CPU", "LibreHardwareMonitor", t),
            ["cpu.temperature"] = new("cpu.temperature", s.Cpu.Temperature, "°C", "CPU", "LibreHardwareMonitor", t),
            ["cpu.frequency"] = new("cpu.frequency", s.Cpu.Frequency * 1_000_000, "Hz", "CPU", "LibreHardwareMonitor", t),
            ["cpu.power"] = new("cpu.power", s.Cpu.Power, "W", "CPU", "LibreHardwareMonitor", t),
            ["memory.used"] = new("memory.used", s.Memory.Used * 1_073_741_824, "B", "Memory", "Windows", t),
            ["memory.available"] = new("memory.available", s.Memory.Available * 1_073_741_824, "B", "Memory", "Windows", t),
            ["memory.total"] = new("memory.total", s.Memory.Total * 1_073_741_824, "B", "Memory", "Windows", t),
            ["memory.usage"] = new("memory.usage", s.Memory.Usage, "%", "Memory", "Windows", t),
            ["gpu.usage"] = new("gpu.usage", s.Gpu.Usage, "%", "GPU", "LibreHardwareMonitor", t),
            ["gpu.temperature"] = new("gpu.temperature", s.Gpu.Temperature, "°C", "GPU", "LibreHardwareMonitor", t),
            ["gpu.power"] = new("gpu.power", s.Gpu.Power, "W", "GPU", "LibreHardwareMonitor", t),
            ["system.uptime"] = new("system.uptime", s.System.Uptime.TotalSeconds, "s", "System", "Windows", t)
        };
        foreach (var fan in s.Fans)
        {
            var key = fan.Name.ToLowerInvariant().Replace(" ", ".").Replace("/", ".");
            metrics[$"fan.{key}.speed"] = new($"fan.{key}.speed", fan.Rpm, "RPM", "Fan", "LibreHardwareMonitor", t);
        }
        foreach (var drive in s.Drives)
        {
            var key = drive.Name.TrimEnd(':', '\\', '/').Replace('\\', '_').Replace('/', '_');
            metrics[$"disk.{key}.usage"] = new($"disk.{key}.usage", drive.Usage, "%", "Disk", "Windows", t);
            metrics[$"disk.{key}.free"] = new($"disk.{key}.free", drive.Free, "bytes", "Disk", "Windows", t);
        }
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
