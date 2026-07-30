using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Dashboard.Infrastructure.Data;

public interface ICachedSettingsService
{
    Task<bool> IsDashboardAuthRequiredAsync(CancellationToken cancellationToken = default);
    Task<bool> IsRegistrationEnabledAsync(CancellationToken cancellationToken = default);
    Task<bool> IsFeatureDisabledAsync(string settingKey, CancellationToken cancellationToken = default);
    void InvalidateAuthSettingCache();
    void InvalidateSettingCache(string settingKey);
    void InvalidateAllCaches();
}

public sealed class CachedSettingsService(
    IDbContextFactory<NovaDbContext> dbFactory,
    IMemoryCache cache) : ICachedSettingsService
{
    private const string AuthRequiredCacheKey = "Settings_DashboardAuthRequired";
    private const string RegistrationCacheKey = "Settings_RegistrationEnabled";
    private const string FeatureCachePrefix = "Settings_Feature_";
    private static readonly TimeSpan CacheExpiration = TimeSpan.FromMinutes(15);
    private static readonly string[] FeatureKeys =
    [
        "features.powerControlDisabled",
        "features.touchInputDisabled",
        "features.desktopViewDisabled"
    ];

    public Task<bool> IsDashboardAuthRequiredAsync(CancellationToken cancellationToken = default) =>
        GetBooleanSettingAsync("dashboard.authRequired", AuthRequiredCacheKey, false, cancellationToken);

    public Task<bool> IsRegistrationEnabledAsync(CancellationToken cancellationToken = default) =>
        GetBooleanSettingAsync("registration.enabled", RegistrationCacheKey, true, cancellationToken);

    public Task<bool> IsFeatureDisabledAsync(string settingKey, CancellationToken cancellationToken = default)
    {
        if (!FeatureKeys.Contains(settingKey, StringComparer.Ordinal))
            return Task.FromResult(false);
        return GetBooleanSettingAsync(settingKey, FeatureCachePrefix + settingKey, false, cancellationToken);
    }

    private async Task<bool> GetBooleanSettingAsync(string settingKey, string cacheKey, bool defaultValue, CancellationToken cancellationToken)
    {
        var value = await cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheExpiration;
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var setting = await db.ApplicationSettings.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Key == settingKey, cancellationToken);
            return setting is null ? defaultValue : string.Equals(setting.Value, "true", StringComparison.OrdinalIgnoreCase);
        });
        return value;
    }

    public void InvalidateAuthSettingCache() => cache.Remove(AuthRequiredCacheKey);

    public void InvalidateSettingCache(string settingKey)
    {
        if (settingKey == "dashboard.authRequired") InvalidateAuthSettingCache();
        if (settingKey == "registration.enabled") cache.Remove(RegistrationCacheKey);
        if (FeatureKeys.Contains(settingKey, StringComparer.Ordinal)) cache.Remove(FeatureCachePrefix + settingKey);
    }

    public void InvalidateAllCaches()
    {
        cache.Remove(AuthRequiredCacheKey);
        cache.Remove(RegistrationCacheKey);
        foreach (var key in FeatureKeys) cache.Remove(FeatureCachePrefix + key);
    }
}
