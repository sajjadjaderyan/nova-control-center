using Dashboard.Core;

namespace Dashboard.Infrastructure;

/// <summary>Unprivileged system-info adapter. Hardware facts come from the hardware service.</summary>
public sealed class WindowsSystemInfoProvider(IHardwareMonitorService monitor) : ISystemInfoProvider
{
    public async Task<SystemInfoState> GetAsync(CancellationToken ct)
    {
        var state = await monitor.GetCurrentAsync(ct);
        var snapshot = state.Snapshot;
        return new SystemInfoState(
            snapshot.System.Manufacturer,
            snapshot.System.Model,
            snapshot.Cpu.Model,
            snapshot.Gpu.Name,
            snapshot.Memory.Total,
            snapshot.System.OperatingSystem,
            System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString());
    }
}
