using System.Collections.Concurrent;
using Dashboard.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dashboard.Application;

public sealed class MetricHistoryService(
    IMetricRegistry registry,
    ILogger<MetricHistoryService> log) : BackgroundService, IMetricHistoryService
{
    private readonly ConcurrentDictionary<string, List<MetricHistoryPoint>> history = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<MetricHistoryPoint> GetHistory(string metricId, TimeSpan range)
    {
        var since = DateTimeOffset.UtcNow - range;
        if (!history.TryGetValue(metricId, out var list)) return [];
        lock (list)
        {
            return list.Where(x => x.Timestamp >= since).ToArray();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var values = await registry.GetValuesAsync(stoppingToken);
                foreach (var pair in values)
                {
                    if (pair.Value.Value is null) continue;
                    var list = history.GetOrAdd(pair.Key, _ => []);
                    lock (list)
                    {
                        list.Add(new MetricHistoryPoint(
                            pair.Value.Timestamp ?? DateTimeOffset.UtcNow,
                            pair.Value.Value,
                            pair.Value.Unit));
                        var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromDays(1);
                        list.RemoveAll(x => x.Timestamp < cutoff);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                log.LogDebug(ex, "Metric history poll failed");
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken)) break;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
