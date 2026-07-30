using Dashboard.Core;
namespace Dashboard.Application;
/// <summary>Unified metric discovery and value lookup for future widgets and providers.</summary>
public sealed class MetricRegistry(IEnumerable<IMetricProvider> providers) : IMetricRegistry
{
 public IReadOnlyList<MetricDefinition> GetDefinitions()=>providers.SelectMany(x=>x.GetDefinitions()).GroupBy(x=>x.Id,StringComparer.OrdinalIgnoreCase).Select(x=>x.First()).OrderBy(x=>x.Category).ThenBy(x=>x.Name).ToArray();
 public async Task<IReadOnlyDictionary<string,MetricValue>> GetValuesAsync(CancellationToken ct){var result=new Dictionary<string,MetricValue>(StringComparer.OrdinalIgnoreCase);foreach(var provider in providers){foreach(var pair in await provider.GetValuesAsync(ct))result[pair.Key]=pair.Value;}return result;}
 public async Task<MetricValue?> GetValueAsync(string metricId,CancellationToken ct){var values=await GetValuesAsync(ct);return values.TryGetValue(metricId,out var value)?value:null;}
 public async Task<HardwareState?> GetHardwareStateAsync(CancellationToken ct){var provider=providers.OfType<IHardwareMetricProvider>().FirstOrDefault();return provider is null?null:await provider.GetHardwareStateAsync(ct);}
}
