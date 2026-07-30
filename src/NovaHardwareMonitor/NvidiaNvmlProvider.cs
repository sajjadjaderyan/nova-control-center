using System.Runtime.InteropServices;
using System.Text;

namespace NovaHardwareMonitor;

/// <summary>Optional NVIDIA-only NVML adapter. It is used when nvml.dll is present.</summary>
internal static class NvidiaNvmlProvider
{
    const uint NvmlSuccess = 0;
    const uint TemperatureGpu = 0;
    const int NameLength = 96;
    [StructLayout(LayoutKind.Sequential)] struct Utilization { public uint Gpu; public uint Memory; }
    [StructLayout(LayoutKind.Sequential)] struct Memory { public ulong Total; public ulong Free; public ulong Used; }
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlInit_v2();
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlShutdown();
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlDeviceGetCount_v2(out uint count);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlDeviceGetTemperature(IntPtr device, uint sensorType, out uint temperature);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization utilization);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern uint nvmlDeviceGetMemoryInfo(IntPtr device, out Memory memory);

    public static bool TryRead(string preferredName, out string name, out double usage, out double temperature, out double power, out double vramUsedMb, out double vramTotalMb)
    {
        name = "Unknown NVIDIA GPU"; usage = temperature = power = vramUsedMb = vramTotalMb = 0;
        try
        {
            if (nvmlInit_v2() != NvmlSuccess) return false;
            try
            {
                if (nvmlDeviceGetCount_v2(out var count) != NvmlSuccess || count == 0) return false;
                IntPtr selected = IntPtr.Zero; var selectedName = "";
                for (uint i = 0; i < count; i++)
                {
                    if (nvmlDeviceGetHandleByIndex_v2(i, out var handle) != NvmlSuccess) continue;
                    var sb = new StringBuilder(NameLength); if (nvmlDeviceGetName(handle, sb, NameLength) != NvmlSuccess) continue;
                    var candidate = sb.ToString(); if (selected == IntPtr.Zero || candidate.Equals(preferredName, StringComparison.OrdinalIgnoreCase)) { selected = handle; selectedName = candidate; }
                }
                if (selected == IntPtr.Zero) return false;
                name = selectedName;
                if (nvmlDeviceGetUtilizationRates(selected, out var util) == NvmlSuccess) usage = Math.Clamp(util.Gpu, 0, 100);
                if (nvmlDeviceGetTemperature(selected, TemperatureGpu, out var temp) == NvmlSuccess) temperature = temp;
                if (nvmlDeviceGetPowerUsage(selected, out var mw) == NvmlSuccess) power = mw / 1000d;
                if (nvmlDeviceGetMemoryInfo(selected, out var mem) == NvmlSuccess) { vramUsedMb = mem.Used / 1024d / 1024; vramTotalMb = mem.Total / 1024d / 1024; }
                return true;
            }
            finally { try { nvmlShutdown(); } catch { } }
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        catch (BadImageFormatException) { return false; }
        catch { return false; }
    }
}
