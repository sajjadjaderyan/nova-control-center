namespace Dashboard.Core;

/// <summary>Wire contract shared by the normal user application and the elevated monitor.</summary>
public static class HardwareMonitoringProtocol
{
    public const int ApiVersion = 2;
    public const string ServiceName = "NovaControlCenter.HardwareMonitor";
    public const string ServiceDisplayName = "Nova Control Center Hardware Monitor";
    public const string PipeName = "NovaControlCenter.HardwareMonitor.v2";
}

public sealed record HardwareMonitorRequest(int ApiVersion, string Operation);
public sealed record HardwareMonitorResponse(int ApiVersion, bool Success, string? Error, HardwareState? State);
public sealed record HardwareMonitorHealth(int ApiVersion, string ServiceName, bool IsHealthy, string State, string? Detail = null);
