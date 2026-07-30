using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Dashboard.Core;
using LibreHardwareMonitor.Hardware;
using Microsoft.Extensions.Logging;

namespace NovaHardwareMonitor;

/// <summary>All privileged hardware access. The dashboard never instantiates this type.</summary>
internal sealed class LibreHardwareMonitorBackend : IHardwareSensorBackend
{
    readonly ILogger<LibreHardwareMonitorBackend> log;
    public string Id => "LibreHardwareMonitor";
    public bool TryInitialize() => TryOpen(force: true);
    readonly WddmGpuReader wddm;
    readonly Computer computer;
    readonly object sync = new();
    string cpuModel = "Unknown CPU";
    DateTime lastMemory;
    double totalMemory, availableMemory, memoryFrequency;
    ulong previousIdle, previousKernel, previousUser;
    DateTime nextOpenAttempt, lastNetworkRead;
    long lastNetworkSent, lastNetworkReceived;
    bool ready;

    public bool IsReady => ready;
    public int HardwareCount { get; private set; }
    public int SensorCount { get; private set; }

    public LibreHardwareMonitorBackend(ILogger<LibreHardwareMonitorBackend> log, WddmGpuReader wddm)
    {
        this.log = log; this.wddm = wddm;
        computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsControllerEnabled = true,
            IsStorageEnabled = true,
            IsNetworkEnabled = true,
            IsBatteryEnabled = true,
            IsPsuEnabled = true
        };
        // Embedded-controller support was added/renamed across 0.9.x builds. Set it
        // by reflection so a supported package enables it without breaking older builds.
        SetOptionalFlag("IsEmbeddedControllerEnabled", true);
        TryOpen(force: true);
    }

    void DumpSensorTree(IHardware node, string path)
    {
        foreach (var sensor in node.Sensors) log.LogDebug("LHM sensor {HardwareType} {Path} | {Type} | {Name} | {Identifier} | {Value}", node.HardwareType, path, sensor.SensorType, sensor.Name, sensor.Identifier, sensor.Value);
        foreach (var child in node.SubHardware) DumpSensorTree(child, $"{path}/{child.Name}");
    }

    void SetOptionalFlag(string name, bool value)
    {
        try { computer.GetType().GetProperty(name)?.SetValue(computer, value); }
        catch (Exception ex) { log.LogDebug(ex, "Optional LHM flag {Flag} is unavailable", name); }
    }

    bool TryOpen(bool force = false)
    {
        if (!OperatingSystem.IsWindows()) return false;
        lock (sync)
        {
            if (ready && !force) return true;
            if (!force && DateTime.UtcNow < nextOpenAttempt) return false;
            try
            {
                try { computer.Close(); } catch { }
                computer.Open();
                ready = true;
                nextOpenAttempt = DateTime.UtcNow.AddSeconds(1);
                log.LogInformation("Hardware provider initialized: {HardwareCount} hardware nodes", computer.Hardware.Count());
                foreach (var node in computer.Hardware) DumpSensorTree(node, node.Name);
                return true;
            }
            catch (Exception ex)
            {
                ready = false;
                nextOpenAttempt = DateTime.UtcNow.AddSeconds(10);
                log.LogWarning(ex, "LibreHardwareMonitor initialization failed; retrying later");
                return false;
            }
        }
    }

    public SensorSnapshot Read()
    {
        TryOpen();
        var fans = new List<FanReading>();
        var gpuCandidates = new List<GpuCandidate>();
        var cpuTemp = 0d; var cpuFrequency = 0d; var cpuPower = 0d;
        HardwareCount = 0; SensorCount = 0;

        foreach (var hardware in computer.Hardware)
            VisitHardware(hardware, fans, gpuCandidates, ref cpuTemp, ref cpuFrequency, ref cpuPower);

        if (fans.Count == 0) fans.AddRange(ReadWindowsFans());
        var selectedGpu = SelectPrimaryGpu(gpuCandidates);
        var wddmTelemetry = wddm.Read();
        if (selectedGpu.Hardware?.HardwareType == HardwareType.GpuNvidia && NvidiaNvmlProvider.TryRead(selectedGpu.Name, out var nvmlName, out var nvmlUsage, out var nvmlTemp, out var nvmlPower, out var nvmlUsed, out var nvmlTotal))
            selectedGpu.ApplyVendorTelemetry(nvmlName, nvmlUsage, nvmlTemp, nvmlPower, nvmlUsed, nvmlTotal);
        else if (selectedGpu.Hardware?.HardwareType == HardwareType.GpuIntel && wddmTelemetry.Usage > 0)
            selectedGpu.ApplyWddmTelemetry(wddmTelemetry.Usage, wddmTelemetry.DedicatedBytes, wddmTelemetry.SharedBytes);
        var memory = ReadMemory();
        if (cpuModel == "Unknown CPU") cpuModel = Query("Win32_Processor", "Name");
        if (cpuFrequency <= 0) cpuFrequency = QueryNumber("Win32_Processor", "CurrentClockSpeed");
        if (cpuTemp <= 0) cpuTemp = QueryCpuTemperature();
        var drives = DriveInfo.GetDrives().Where(x => x.IsReady).Select(x => new DriveMetrics(x.Name, x.TotalSize - x.AvailableFreeSpace, x.TotalSize, x.AvailableFreeSpace, 0, 0, 0)).ToArray();
        var (upload, download) = ReadNetwork();

        return new SensorSnapshot(
            DateTimeOffset.UtcNow,
            new(ReadCpuUsage(), cpuTemp, cpuFrequency, cpuPower) { Model = cpuModel },
            new(selectedGpu.Usage, selectedGpu.Temperature, selectedGpu.VramUsed, selectedGpu.VramTotal, selectedGpu.Power) { Name = selectedGpu.Name },
            memory,
            drives,
            new(upload, download, 0),
            new(TimeSpan.FromMilliseconds(Environment.TickCount64), Environment.MachineName, ReadOperatingSystem(), ready)
            {
                Manufacturer = Query("Win32_ComputerSystem", "Manufacturer"),
                Model = Query("Win32_ComputerSystem", "Model")
            })
        { Fans = fans.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToArray() };
    }

    void VisitHardware(IHardware hardware, List<FanReading> fans, List<GpuCandidate> gpus, ref double cpuTemp, ref double cpuFrequency, ref double cpuPower)
    {
        HardwareCount++;
        try
        {
            hardware.Update();
            foreach (var sensor in hardware.Sensors)
            {
                SensorCount++;
                try { ReadSensor(hardware, sensor, fans, gpus, ref cpuTemp, ref cpuFrequency, ref cpuPower); }
                catch (Exception ex) { log.LogDebug(ex, "Sensor read failed: {Hardware}/{Sensor}", hardware.Name, sensor.Name); }
            }
        }
        catch (Exception ex) { log.LogWarning(ex, "Hardware node update failed: {Hardware} ({Type}); continuing with independent nodes", hardware.Name, hardware.HardwareType); }

        // LHM does not cascade Update() into SubHardware. Always recurse independently.
        // Guard enumeration too: a broken controller must not prevent sibling nodes from being read.
        try
        {
            foreach (var child in hardware.SubHardware)
                VisitHardware(child, fans, gpus, ref cpuTemp, ref cpuFrequency, ref cpuPower);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "SubHardware traversal failed: {Hardware} ({Type})", hardware.Name, hardware.HardwareType);
        }
    }

    void ReadSensor(IHardware hardware, ISensor sensor, List<FanReading> fans, List<GpuCandidate> gpus, ref double cpuTemp, ref double cpuFrequency, ref double cpuPower)
    {
        if (sensor.Value is not { } value || !double.IsFinite(value)) return;
        var name = sensor.Name.Trim(); var lower = name.ToLowerInvariant();
        if (sensor.SensorType == SensorType.Fan && value >= 0) fans.Add(new(name, value));
        if (hardware.HardwareType == HardwareType.Cpu)
        {
            cpuModel = hardware.Name;
            // CPU sensor names vary between LHM backends and versions. Once the node
            // is known to be a CPU, use its typed sensors rather than requiring
            // an English name such as "Package" or "Core".
            if (sensor.SensorType == SensorType.Temperature) cpuTemp = Math.Max(cpuTemp, value);
            if (sensor.SensorType == SensorType.Clock) cpuFrequency = Math.Max(cpuFrequency, value);
            if (sensor.SensorType == SensorType.Power) cpuPower = Math.Max(cpuPower, value);
        }
        if (hardware.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
        {
            var candidate = gpus.FirstOrDefault(x => ReferenceEquals(x.Hardware, hardware));
            if (candidate is null) { candidate = new GpuCandidate(hardware); gpus.Add(candidate); }
            candidate.Accept(sensor.SensorType, name, lower, value);
        }
    }

    static GpuCandidate SelectPrimaryGpu(List<GpuCandidate> candidates)
    {
        return candidates.OrderByDescending(x => x.Hardware?.HardwareType == HardwareType.GpuNvidia ? 3 : x.Hardware?.HardwareType == HardwareType.GpuAmd ? 2 : x.Hardware?.HardwareType == HardwareType.GpuIntel ? 1 : 0).ThenByDescending(x => x.HasUsefulData).FirstOrDefault() ?? new GpuCandidate(null);
    }

    sealed class GpuCandidate
    {
        public IHardware? Hardware { get; }
        public string Name => HasVendorTelemetry ? VendorName ?? "Unknown NVIDIA GPU" : Hardware?.Name ?? "Unknown GPU";
        double usage, temperature, power, vramUsed, vramTotal;
        public double Usage => HasVendorTelemetry ? VendorUsage : usage;
        public double Temperature => HasVendorTelemetry ? VendorTemperature : temperature;
        public double Power => HasVendorTelemetry ? VendorPower : power;
        public double VramUsed => HasVendorTelemetry ? VendorVramUsed : vramUsed;
        public double VramTotal => HasVendorTelemetry ? VendorVramTotal : vramTotal;
        public bool HasUsefulData { get; private set; }
        double? exactUsage, d3dUsage, fallbackDedicated, fallbackShared;
        bool nativeVramUsed, nativeVramTotal;
        public GpuCandidate(IHardware? hardware) => Hardware = hardware;
        public void ApplyVendorTelemetry(string name, double usage, double temperature, double power, double vramUsed, double vramTotal)
        {
            VendorName = name; VendorUsage = usage; VendorTemperature = temperature; VendorPower = power; VendorVramUsed = vramUsed; VendorVramTotal = vramTotal; HasVendorTelemetry = true;
        }
        public void ApplyWddmTelemetry(double gpuUsage, double dedicatedBytes, double sharedBytes)
        {
            usage = Math.Clamp(gpuUsage, 0, 100);
            if (dedicatedBytes > 0 || sharedBytes > 0) { vramUsed = (dedicatedBytes + sharedBytes) / 1024d / 1024; }
        }
        public bool HasVendorTelemetry { get; private set; }
        public string? VendorName { get; private set; }
        public double VendorUsage { get; private set; }
        public double VendorTemperature { get; private set; }
        public double VendorPower { get; private set; }
        public double VendorVramUsed { get; private set; }
        public double VendorVramTotal { get; private set; }
        public void Accept(SensorType type, string raw, string lower, double value)
        {
            if (type == SensorType.Temperature) { temperature = Math.Max(temperature, value); HasUsefulData = true; }
            if (type == SensorType.Load)
            {
                // Prefer one explicit core-load sensor. Do not blend it with D3D engines.
                if (string.Equals(raw, "GPU Core", StringComparison.OrdinalIgnoreCase)) exactUsage = value;
                else if ((lower.Contains("d3d") && (lower.Contains("3d") || lower.Contains("render"))) && !lower.Contains("memory") && !lower.Contains("video") && !lower.Contains("copy") && !lower.Contains("encode") && !lower.Contains("decode")) d3dUsage = Math.Max(d3dUsage ?? 0, value);
                else if (exactUsage is null && d3dUsage is null && lower.Contains("core")) exactUsage = value;
                usage = Math.Clamp(exactUsage ?? d3dUsage ?? 0, 0, 100);
                HasUsefulData = true;
            }
            if (type == SensorType.Power && (string.Equals(raw, "GPU Power", StringComparison.OrdinalIgnoreCase) || string.Equals(raw, "GPU Package Power", StringComparison.OrdinalIgnoreCase) || string.Equals(raw, "Total Board Power", StringComparison.OrdinalIgnoreCase) || lower.Contains("gpu package") || lower.Contains("total board"))) power = value;
            if (type == SensorType.SmallData || type == SensorType.Data)
            {
                // Native driver VRAM values take precedence over Windows D3D accounting.
                if (string.Equals(raw, "GPU Memory Used", StringComparison.OrdinalIgnoreCase) || string.Equals(raw, "GPU Memory Usage", StringComparison.OrdinalIgnoreCase)) { vramUsed = value; nativeVramUsed = true; }
                else if (string.Equals(raw, "GPU Memory Total", StringComparison.OrdinalIgnoreCase)) { vramTotal = value; nativeVramTotal = true; }
                else if (!nativeVramUsed && lower.Contains("d3d dedicated memory used")) fallbackDedicated = value;
                else if (!nativeVramUsed && lower.Contains("d3d shared memory used")) fallbackShared = value;
                if (!nativeVramUsed && fallbackDedicated is not null) vramUsed = fallbackDedicated.Value + (fallbackShared ?? 0);
                HasUsefulData = true;
            }
        }
    }

    MemoryMetrics ReadMemory()
    {
        try
        {
            if ((DateTime.UtcNow - lastMemory).TotalSeconds >= 2 || totalMemory <= 0)
            {
                using var query = new ManagementObjectSearcher("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem");
                foreach (ManagementObject item in query.Get()) { totalMemory = Convert.ToDouble(item["TotalVisibleMemorySize"]) / 1024 / 1024; availableMemory = Convert.ToDouble(item["FreePhysicalMemory"]) / 1024 / 1024; break; }
                using var frequencyQuery = new ManagementObjectSearcher("SELECT ConfiguredClockSpeed, Speed FROM Win32_PhysicalMemory");
                var frequencies = frequencyQuery.Get().Cast<ManagementObject>()
                    .Select(x => Convert.ToDouble(x["ConfiguredClockSpeed"] ?? x["Speed"] ?? 0))
                    .Where(x => x > 0)
                    .ToArray();
                // DIMMs normally share one controller clock; average populated readings
                // so a multi-DIMM machine is handled without relying on the first row.
                memoryFrequency = frequencies.Length == 0 ? 0 : frequencies.Average(); lastMemory = DateTime.UtcNow;
            }
            return new(Math.Max(0, totalMemory - availableMemory), totalMemory, availableMemory) { Frequency = memoryFrequency };
        }
        catch (Exception ex) { log.LogDebug(ex, "Memory query failed"); return new(0, 0, 0) { Frequency = memoryFrequency }; }
    }

    static List<FanReading> ReadWindowsFans()
    {
        var result = new List<FanReading>();
        try { using var query = new ManagementObjectSearcher("SELECT Name, DesiredSpeed, CurrentSpeed FROM Win32_Fan"); foreach (ManagementObject fan in query.Get()) { var name = fan["Name"]?.ToString()?.Trim(); var value = fan["CurrentSpeed"] ?? fan["DesiredSpeed"]; if (!string.IsNullOrWhiteSpace(name) && value is not null && double.TryParse(value.ToString(), out var rpm) && rpm >= 0) result.Add(new(name, rpm)); } } catch { }
        return result;
    }

    double ReadCpuUsage()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        static ulong ToUInt64(System.Runtime.InteropServices.ComTypes.FILETIME t) => ((ulong)(uint)t.dwHighDateTime << 32) | (uint)t.dwLowDateTime;
        var i = ToUInt64(idle); var k = ToUInt64(kernel); var u = ToUInt64(user); if (previousKernel == 0) { previousIdle = i; previousKernel = k; previousUser = u; return 0; }
        var idleDelta = i - previousIdle; var total = (k - previousKernel) + (u - previousUser); previousIdle = i; previousKernel = k; previousUser = u; return total == 0 ? 0 : Math.Clamp((total - idleDelta) * 100d / total, 0, 100);
    }

    static string ReadOperatingSystem() => Environment.OSVersion.VersionString;
    static double QueryCpuTemperature()
    {
        // MSAcpi_ThermalZoneTemperature can be event/cache driven on laptops.
        // Prefer the Windows high-precision thermal performance counter, then use
        // the ACPI class only as a fallback.
        try
        {
            using var perf = new ManagementObjectSearcher("SELECT HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            var values = perf.Get().Cast<ManagementObject>().Select(x => Convert.ToDouble(x["HighPrecisionTemperature"] ?? 0) / 10d - 273.15d).Where(x => x > 0 && x < 150).ToArray();
            if (values.Length > 0) return values.Max();
        }
        catch { }
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\wmi"), new ObjectQuery("SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"));
            var values = searcher.Get().Cast<ManagementObject>().Select(x => Convert.ToDouble(x["CurrentTemperature"] ?? 0) / 10d - 273.15d).Where(x => x > 0 && x < 150).ToArray();
            return values.Length == 0 ? 0 : values.Max();
        }
        catch { return 0; }
    }
    static double QueryNumber(string cls, string prop) { try { using var q=new ManagementObjectSearcher($"SELECT {prop} FROM {cls}"); foreach(ManagementObject x in q.Get()) return Convert.ToDouble(x[prop]??0); } catch { } return 0; }
    static string Query(string cls, string prop) { try { using var q = new ManagementObjectSearcher($"SELECT {prop} FROM {cls}"); foreach (ManagementObject x in q.Get()) return x[prop]?.ToString()?.Trim() ?? "Unknown CPU"; } catch { } return "Unknown CPU"; }
    (double Upload, double Download) ReadNetwork() { try { var stats = NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up).Select(x => x.GetIPv4Statistics()).ToArray(); var sent=stats.Sum(x=>(long)x.BytesSent); var received=stats.Sum(x=>(long)x.BytesReceived); var now=DateTime.UtcNow; var seconds=Math.Max(.1,(now-lastNetworkRead).TotalSeconds); var upload=lastNetworkRead==DateTime.MinValue?0:Math.Max(0,(sent-lastNetworkSent)/seconds); var download=lastNetworkRead==DateTime.MinValue?0:Math.Max(0,(received-lastNetworkReceived)/seconds); lastNetworkRead=now;lastNetworkSent=sent;lastNetworkReceived=received;return(upload,download);}catch{return(0,0);}}
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemTimes(out System.Runtime.InteropServices.ComTypes.FILETIME idle, out System.Runtime.InteropServices.ComTypes.FILETIME kernel, out System.Runtime.InteropServices.ComTypes.FILETIME user);
    public void Dispose() { try { computer.Close(); } catch { } }
}
