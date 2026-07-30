using Dashboard.Core;
namespace Dashboard.Hardware;
public sealed class HardwareMetricProvider(IHardwareMonitorService monitor) : IHardwareMetricProvider
{
    public string Name => "Hardware Monitor";
    public Task<HardwareState> GetHardwareStateAsync(CancellationToken ct) => monitor.GetCurrentAsync(ct);
    static readonly IReadOnlyList<MetricDefinition> Definitions = BuildDefinitions();

    public IReadOnlyList<MetricDefinition> GetDefinitions()
    {
        var list = new List<MetricDefinition>(Definitions);
        try
        {
            var state = monitor.GetCurrentAsync(CancellationToken.None).GetAwaiter().GetResult();
            foreach (var metric in state.Metrics.Values.Where(x => x.Id.StartsWith("disk.", StringComparison.OrdinalIgnoreCase) && x.Id.Contains("activity", StringComparison.OrdinalIgnoreCase)))
                list.Add(new(metric.Id, metric.Id.Replace("disk.", "Disk ").Replace(".activity", " Activity").Replace('.', ' '), "Storage activity", "Disk", metric.Unit, MetricDataType.Number, Name, 1, true));
            foreach (var drive in state.Snapshot.Drives)
            {
                var key = drive.Name.TrimEnd(':', '\\', '/').Replace('\\', '_').Replace('/', '_');
                list.Add(new($"disk.{key}.usage", $"{drive.Name} Usage", $"Space used on {drive.Name}", "Disk", "%", MetricDataType.Number, Name, 1, true));
                list.Add(new($"disk.{key}.free", $"{drive.Name} Free Space", $"Free space on {drive.Name}", "Disk", "B", MetricDataType.Number, Name, 1, true));
            }
            foreach (var fan in state.Snapshot.Fans.Where(x => double.IsFinite(x.Rpm) && x.Rpm >= 0))
            {
                var key = FanKey(fan.Name);
                list.Add(new($"fan.{key}.speed", FriendlyFanName(fan.Name), $"Fan speed reported by {fan.Name}", "Fan", "RPM", MetricDataType.Number, Name, 1, true));
            }
        }
        catch { }
        return list.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToArray();
    }

    public async Task<IReadOnlyDictionary<string, MetricValue>> GetValuesAsync(CancellationToken ct)
    {
        var state = await monitor.GetCurrentAsync(ct);
        var s = state.Snapshot;
        var values = new Dictionary<string, MetricValue>(state.Metrics, StringComparer.OrdinalIgnoreCase)
        {
            ["cpu.name"] = new("cpu.name", null, "", "CPU", Name, s.Timestamp, s.Cpu.Model),
            ["gpu.name"] = new("gpu.name", null, "", "GPU", Name, s.Timestamp, s.Gpu.Name)
        };
        // GPU and memory metric units are normalized by the active service backend.
        // Do not remap or double-convert them here.
        Add(values, "system.uptime", s.System.Uptime.TotalSeconds, "s", "System", s.Timestamp);
        return values;
    }

    static void Add(Dictionary<string, MetricValue> values, string id, double value, string unit, string category, DateTimeOffset timestamp) => values[id] = new(id, value, unit, category, "Hardware Monitor", timestamp);
    static void AddIfAvailable(Dictionary<string, MetricValue> values, string id, double value, string unit, string category, DateTimeOffset timestamp, bool available) { if (available) Add(values, id, value, unit, category, timestamp); }
    static string FanKey(string name) => name.Trim().ToLowerInvariant().Replace(" ", ".").Replace("·", ".").Replace("/", ".").Replace("\\", ".").Replace(":", "");
    static string FriendlyFanName(string raw)
    {
        var name = raw.Trim();
        var lower = name.ToLowerInvariant();
        if (lower.Contains("cpu") || lower.Contains("processor")) return "CPU Fan";
        if (lower.Contains("gpu") || lower.Contains("graphics") || lower.Contains("video")) return "GPU Fan";
        if (lower.Contains("pump") || lower.Contains("aio") || lower.Contains("water")) return "Pump";
        if (lower.Contains("rear")) return "Rear Chassis Fan";
        if (lower.Contains("front")) return "Front Chassis Fan";
        if (lower.Contains("chassis") || lower.Contains("case") || lower.Contains("system")) return "Chassis Fan";
        return name.EndsWith("fan", StringComparison.OrdinalIgnoreCase) ? name : $"{name} Fan";
    }
    static IReadOnlyList<MetricDefinition> BuildDefinitions()
    {
        var list = new List<MetricDefinition>(); void Add(string id, string name, string desc, string cat, string unit, double hz = 1, bool available = true, MetricDataType type = MetricDataType.Number) => list.Add(new(id, name, desc, cat, unit, type, "Hardware Monitor", hz, available));
        Add("cpu.name", "CPU Name", "Processor model name", "CPU", "", 1, true, MetricDataType.Text); Add("gpu.name", "GPU Name", "Graphics processor model name", "GPU", "", 1, true, MetricDataType.Text); Add("cpu.usage", "CPU Usage", "Total processor utilization", "CPU", "%"); Add("cpu.temperature", "CPU Temperature", "Package temperature", "CPU", "°C"); Add("cpu.frequency", "CPU Frequency", "Current CPU clock speed", "CPU", "Hz"); Add("cpu.power", "CPU Power", "CPU package power", "CPU", "W"); Add("memory.used", "Memory Used", "Physical memory in use", "Memory", "B"); Add("memory.available", "Memory Available", "Available physical memory", "Memory", "B"); Add("memory.total", "Memory Total", "Installed physical memory", "Memory", "B"); Add("memory.usage", "Memory Usage", "Physical memory utilization", "Memory", "%"); Add("memory.frequency", "Memory Frequency", "Configured memory clock", "Memory", "Hz"); Add("gpu.usage", "GPU Usage", "Graphics processor utilization", "GPU", "%", 1, false); Add("gpu.temperature", "GPU Temperature", "Graphics processor temperature", "GPU", "°C", 1, false); Add("gpu.vram.used", "GPU VRAM Used", "Video memory in use", "GPU", "B", 1, false); Add("gpu.vram.total", "GPU VRAM Total", "Total video memory", "GPU", "B", 1, false); Add("gpu.power", "GPU Power", "Graphics processor power", "GPU", "W", 1, false); Add("system.uptime", "System Uptime", "Operating system uptime", "System", "s"); return list;
    }
}
