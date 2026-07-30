namespace Dashboard.Core;

public static class HardwareMonitoringProtocol
{
    public const int ApiVersion = 2;
    public const string ServiceName = "NovaControlCenter.HardwareMonitor";
    public const string ServiceDisplayName = "Nova Control Center Hardware Monitor";
    public const string PipeName = "NovaControlCenter.HardwareMonitor.v2";
}
public sealed record HardwareMonitorRequest(int ApiVersion, string Operation);
public sealed record HardwareComparison(double? CurrentCpuTemperature, double? OpenHardwareMonitorCpuTemperature, double? CurrentCpuPower, double? OpenHardwareMonitorCpuPower, double? CurrentGpuUsage, double? OpenHardwareMonitorGpuUsage, double? CurrentGpuTemperature, double? OpenHardwareMonitorGpuTemperature, double? CurrentGpuPower, double? OpenHardwareMonitorGpuPower, DateTimeOffset Timestamp, string? OpenHardwareMonitorError = null)
{
    public IReadOnlyDictionary<string, double?> CurrentMetrics { get; init; } = new Dictionary<string, double?>();
    public IReadOnlyDictionary<string, double?> OpenHardwareMonitorMetrics { get; init; } = new Dictionary<string, double?>();
}
public sealed record HardwareMonitorResponse(int ApiVersion, bool Success, string? Error, HardwareState? State, HardwareComparison? Comparison = null);
public sealed record HardwareMonitorHealth(int ApiVersion, string ServiceName, bool IsHealthy, string State, string? Detail = null);
