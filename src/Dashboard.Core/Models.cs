namespace Dashboard.Core;

public sealed record FanReading(string Name,double Rpm);
public sealed record DiskActivityReading(string Name,double? TotalActivity,double? ReadActivity,double? WriteActivity,double? ReadRate=null,double? WriteRate=null);
public sealed record SensorSnapshot(DateTimeOffset Timestamp, CpuMetrics Cpu, GpuMetrics Gpu, MemoryMetrics Memory, IReadOnlyList<DriveMetrics> Drives, NetworkMetrics Network, SystemMetrics System) { public IReadOnlyList<FanReading> Fans { get; init; } = Array.Empty<FanReading>(); public IReadOnlyList<DiskActivityReading> DiskActivity { get; init; } = Array.Empty<DiskActivityReading>(); }
public sealed record CpuMetrics(double Usage, double Temperature, double Frequency, double Power) { public string Model { get; init; } = "Unknown CPU"; }
public sealed record GpuMetrics(double Usage, double Temperature, double VramUsed, double VramTotal, double Power) { public string Name { get; init; } = "Unknown GPU"; public bool TemperatureAvailable { get; init; } = true; public bool PowerAvailable { get; init; } = true; public bool VramUsedAvailable { get; init; } = true; public bool VramTotalAvailable { get; init; } = true; }
public sealed record MemoryMetrics(double Used, double Total, double Available) { public double Usage => Total <= 0 ? 0 : Used / Total * 100; public double Frequency { get; init; } }
public sealed record DriveMetrics(string Name, double Used, double Total, double Free, double Temperature, double ReadSpeed, double WriteSpeed) { public double Usage => Total <= 0 ? 0 : Used / Total * 100; }
public sealed record NetworkMetrics(double UploadSpeed, double DownloadSpeed, double Ping);
public sealed record SystemMetrics(TimeSpan Uptime, string HostName, string OperatingSystem, bool Healthy)
{
    public string Manufacturer { get; init; } = "Unknown";
    public string Model { get; init; } = "Unknown";
}
public sealed record Note(Guid Id, string Title, string Content, DateTimeOffset UpdatedAt);
public sealed record ServiceStatus(string ServiceName, string DisplayName, string State, bool IsInstalled, string? Detail = null);
public sealed record WidgetDefinition(string Id, string Title, bool Enabled, string Category);
public sealed record DashboardSettings(bool AuthenticationEnabled, bool HttpsEnabled, string WeatherLocation, IReadOnlyList<WidgetDefinition> Widgets);

public enum MetricDataType { Number, Text, Boolean }
public sealed record MetricDefinition(string Id,string Name,string Description,string Category,string Unit,MetricDataType DataType,string Provider,double UpdateFrequencyHz,bool Available);
public sealed record MetricValue(string MetricId,double? Value,string Unit,string Category,string? Source=null,DateTimeOffset? Timestamp=null,string? TextValue=null) { public string Id => MetricId; }
public sealed record HardwareState(SensorSnapshot Snapshot,IReadOnlyDictionary<string,MetricValue> Metrics);
public interface IHardwareMonitorService { Task<HardwareState> GetCurrentAsync(CancellationToken cancellationToken); }
public interface IMetricProvider { string Name { get; } IReadOnlyList<MetricDefinition> GetDefinitions(); Task<IReadOnlyDictionary<string,MetricValue>> GetValuesAsync(CancellationToken cancellationToken); }
public interface IHardwareMetricProvider : IMetricProvider { Task<HardwareState> GetHardwareStateAsync(CancellationToken cancellationToken); }
public sealed record MetricHistoryPoint(DateTimeOffset Timestamp,double? Value,string Unit);
public interface IMetricHistoryService { IReadOnlyList<MetricHistoryPoint> GetHistory(string metricId,TimeSpan range); }
public interface IMetricRegistry { IReadOnlyList<MetricDefinition> GetDefinitions(); Task<IReadOnlyDictionary<string,MetricValue>> GetValuesAsync(CancellationToken cancellationToken); Task<MetricValue?> GetValueAsync(string metricId,CancellationToken cancellationToken); Task<HardwareState?> GetHardwareStateAsync(CancellationToken cancellationToken); }
public interface INoteStore { Task<IReadOnlyList<Note>> GetAllAsync(CancellationToken ct); Task<Note> SaveAsync(Note note, CancellationToken ct); Task<bool> DeleteAsync(Guid id, CancellationToken ct); }
public interface IServiceController { Task<ServiceStatus> GetStatusAsync(CancellationToken ct); Task<ServiceStatus> ExecuteAsync(string action, CancellationToken ct); }
public interface IPowerController { Task ExecuteAsync(string action, CancellationToken ct); }
public sealed record AudioState(int Volume, bool Muted, string OutputDevice, bool Available, string? Detail = null);
public interface IAudioController { Task<AudioState> GetAsync(CancellationToken ct); Task<AudioState> SetVolumeAsync(int volume, CancellationToken ct); Task<AudioState> SetMuteAsync(bool muted, CancellationToken ct); }
public enum IntegrationCategory { Hardware, Weather, AI, Media, System, ExternalApi, Custom }
public sealed record IntegrationField(string Key,string Label,string Type,bool Secret=false);
public sealed record IntegrationStatus(string State,string? Error=null,DateTimeOffset? CheckedAt=null);
public interface IIntegrationProvider { string Id { get; } string Name { get; } string Description { get; } string Icon { get; } IntegrationCategory Category { get; } IReadOnlyList<IntegrationField> ConfigurationFields { get; } Task InitializeAsync(IReadOnlyDictionary<string,string> configuration,CancellationToken cancellationToken); Task<IntegrationStatus> TestConnectionAsync(CancellationToken cancellationToken); Task<object?> GetDataAsync(CancellationToken cancellationToken); }

public sealed record MediaState(bool Available,string PlaybackState,string? Detail=null);
public interface IMediaController { Task<MediaState> GetAsync(CancellationToken ct); Task<MediaState> ControlAsync(string action,CancellationToken ct); }
public sealed record SystemInfoState(string Manufacturer,string Model,string Cpu,string Gpu,double RamGb,string WindowsVersion,string Architecture);
public interface ISystemInfoProvider { Task<SystemInfoState> GetAsync(CancellationToken ct); }

public interface IVirtualHidService { Task MoveMouseAsync(int dx,int dy,CancellationToken ct); Task MouseButtonAsync(string button,bool pressed,CancellationToken ct); Task ScrollAsync(int amount,CancellationToken ct); Task KeyAsync(string key,bool pressed,CancellationToken ct); Task ReleaseAllAsync(CancellationToken ct); }
