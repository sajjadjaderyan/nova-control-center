using System.Management;
using Dashboard.Core;
namespace NovaHardwareMonitor;
internal sealed class SystemIdentityReader
{
    public SystemMetrics Enrich(SystemMetrics system)
    {
        return system with
        {
            Manufacturer = Query("Manufacturer") ?? system.Manufacturer,
            Model = Query("Model") ?? system.Model
        };
    }
    static string? Query(string property)
    {
        try { using var q = new ManagementObjectSearcher($"SELECT {property} FROM Win32_ComputerSystem"); foreach (ManagementObject x in q.Get()) { var value=x[property]?.ToString()?.Trim(); if(!string.IsNullOrWhiteSpace(value)) return value; } } catch { }
        return null;
    }
}
