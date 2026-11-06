using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
namespace Orcai.Infrastructure;

/// <summary>
/// Clears entries after a change was saved. By then the change has happened, so a Redis failure must not turn it into an
/// error for the user: this instance's memory is already clear, and what is left in Redis expires with the entry.
/// </summary>
public sealed class CacheInvalidation(HybridCache cache, ILogger<CacheInvalidation> logger)
{
    public async Task Entry(string key)
    {
        try { await cache.RemoveAsync(key, CancellationToken.None); }
        catch (Exception exception) { logger.LogWarning(exception, "Could not clear cache entry {Key}; it expires on its own.", key); }
    }

    public async Task Platform()
    {
        try { await cache.RemoveByTagAsync(CacheEntries.PlatformTag, CancellationToken.None); }
        catch (Exception exception) { logger.LogWarning(exception, "Could not clear the platform configuration cache; it expires on its own."); }
    }
}
