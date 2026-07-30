using System.Management;
using Dashboard.Core;
namespace NovaHardwareMonitor;

/// <summary>Shared WMI DIMM-speed reader. Independent of the selected sensor backend.</summary>
internal sealed class SystemMemoryReader
{
    public SensorSnapshot Enrich(SensorSnapshot snapshot)
    {
        var values = new List<double>();
        try
        {
            using var query = new ManagementObjectSearcher("SELECT ConfiguredClockSpeed, Speed FROM Win32_PhysicalMemory");
            foreach (ManagementObject dimm in query.Get())
            {
                var configured = ToNumber(dimm["ConfiguredClockSpeed"]);
                var rated = ToNumber(dimm["Speed"]);
                var speed = configured > 0 ? configured : rated;
                if (speed > 0) values.Add(speed);
            }
        }
        catch { }
        if (values.Count == 0) return snapshot with { Memory = snapshot.Memory with { Frequency = 0 } };
        return snapshot with { Memory = snapshot.Memory with { Frequency = values.Average() } };
    }
    static double ToNumber(object? value) => value is null ? 0 : double.TryParse(value.ToString(), out var result) ? result : 0;
}
