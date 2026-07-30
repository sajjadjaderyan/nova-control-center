using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Dashboard.Core;
using Microsoft.Extensions.Logging;
namespace Dashboard.Hardware;
public sealed class HardwareMonitorClient(ILogger<HardwareMonitorClient> log) : IHardwareMonitorService, IAsyncDisposable
{
    const int MaxFrameBytes = 4 * 1024 * 1024;
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    readonly SemaphoreSlim gate = new(1,1); HardwareState? last; DateTime retryAfterUtc; bool loggedHealthy;
    public HardwareMonitorHealth Health { get; private set; } = new(HardwareMonitoringProtocol.ApiVersion,HardwareMonitoringProtocol.ServiceName,false,"Unknown");
    public async Task<HardwareState> GetCurrentAsync(CancellationToken ct)
    { await gate.WaitAsync(ct); try { if(DateTime.UtcNow < retryAfterUtc)return last??Unavailable();var response=await SendAsync(new(HardwareMonitoringProtocol.ApiVersion,"snapshot"),ct);if(response.Success&&response.State is not null){last=response.State;Health=new(HardwareMonitoringProtocol.ApiVersion,HardwareMonitoringProtocol.ServiceName,true,"Running");if(!loggedHealthy){loggedHealthy=true;log.LogInformation("Hardware Monitor IPC connected. CPU temp={CpuTemp}, memory used={MemoryUsed}/{MemoryTotal}, GPU temp={GpuTemp}, drives={DriveCount}",response.State.Snapshot.Cpu.Temperature,response.State.Snapshot.Memory.Used,response.State.Snapshot.Memory.Total,response.State.Snapshot.Gpu.Temperature,response.State.Snapshot.Drives.Count);}return response.State;}Health=new(HardwareMonitoringProtocol.ApiVersion,HardwareMonitoringProtocol.ServiceName,false,"Offline",response.Error);log.LogWarning("Hardware Monitor service rejected snapshot request: {Reason}",response.Error);}catch(Exception ex)when(ex is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException){Health=new(HardwareMonitoringProtocol.ApiVersion,HardwareMonitoringProtocol.ServiceName,false,"Offline",ex.Message);retryAfterUtc=DateTime.UtcNow.AddSeconds(5);log.LogWarning("Hardware Monitor: Offline ({Message})",ex.Message);}finally{gate.Release();}return last??Unavailable();}
    public async Task<HardwareComparison?> GetComparisonAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try { var response=await SendAsync(new(HardwareMonitoringProtocol.ApiVersion,"compare"),ct); return response.Success?response.Comparison:null; }
        catch { return null; }
        finally { gate.Release(); }
    }
    static async Task<HardwareMonitorResponse> SendAsync(HardwareMonitorRequest request,CancellationToken ct)
    { await using var pipe=new NamedPipeClientStream(".",HardwareMonitoringProtocol.PipeName,PipeDirection.InOut,PipeOptions.Asynchronous);using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(5));var token=timeout.Token;await pipe.ConnectAsync(token);var payload=JsonSerializer.SerializeToUtf8Bytes(request,Json);await WriteFrameAsync(pipe,payload,token);var response=await ReadFrameAsync(pipe,token);return JsonSerializer.Deserialize<HardwareMonitorResponse>(response,Json)??new(HardwareMonitoringProtocol.ApiVersion,false,"Invalid service response",null); }
    static async Task WriteFrameAsync(Stream stream,byte[] payload,CancellationToken ct){if(payload.Length>MaxFrameBytes)throw new InvalidDataException("IPC request is too large.");var length=BitConverter.GetBytes(payload.Length);await stream.WriteAsync(length,ct);await stream.WriteAsync(payload,ct);await stream.FlushAsync(ct);}
    static async Task<byte[]> ReadFrameAsync(Stream stream,CancellationToken ct){var header=await ReadExactAsync(stream,4,ct);var length=BitConverter.ToInt32(header,0);if(length<0||length>MaxFrameBytes)throw new InvalidDataException("IPC response frame is invalid.");return await ReadExactAsync(stream,length,ct);}
    static async Task<byte[]> ReadExactAsync(Stream stream,int length,CancellationToken ct){var buffer=new byte[length];var offset=0;while(offset<length){var read=await stream.ReadAsync(buffer.AsMemory(offset,length-offset),ct);if(read==0)throw new EndOfStreamException("Hardware service closed the IPC connection.");offset+=read;}return buffer;}
    static HardwareState Unavailable()=>new(new SensorSnapshot(DateTimeOffset.UtcNow,new(0,0,0,0),new(0,0,0,0,0),new(0,0,0),Array.Empty<DriveMetrics>(),new(0,0,0),new(TimeSpan.Zero,Environment.MachineName,"Unavailable",false)),new Dictionary<string,MetricValue>());
    public ValueTask DisposeAsync(){gate.Dispose();return ValueTask.CompletedTask;}
}
