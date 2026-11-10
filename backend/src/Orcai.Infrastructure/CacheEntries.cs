using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Hybrid;
namespace Orcai.Infrastructure;

/// <summary>
/// What the API caches: data read often and changed rarely, always invalidated by the service that writes it.
/// Quotes, charges, leads and conversations stay out: their state has to be live. Secrets never enter the cache.
/// </summary>
public static class CacheEntries
{
    /// <summary>Clears plans, models and platform settings together: admins edit them rarely.</summary>
    public const string PlatformTag = "platform-config";
    public static readonly string[] PlatformTags = [PlatformTag];

    public const string PlatformSettings = "platform-settings";
    public const string PublicPlans = "public-plans";
    public static string Plan(string code) => "plan:" + code;
    public static string Model(Guid id) => "ai-model:" + id.ToString("N");
    public static string BusinessSettings(Guid business) => "business-settings:" + business.ToString("N");
    public static string UserAccess(Guid user) => "user-access:" + user.ToString("N");
    public static string Logo(string url) => "logo:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)));

    public static readonly HybridCacheEntryOptions Configuration = new() { Expiration = TimeSpan.FromMinutes(10), LocalCacheExpiration = TimeSpan.FromMinutes(1) };
    /// <summary>Blocking removes the entry at once. This short life is the limit if Redis fails at that moment.</summary>
    public static readonly HybridCacheEntryOptions Access = new() { Expiration = TimeSpan.FromSeconds(60), LocalCacheExpiration = TimeSpan.FromSeconds(30) };
    public static readonly HybridCacheEntryOptions Image = new() { Expiration = TimeSpan.FromHours(1), LocalCacheExpiration = TimeSpan.FromMinutes(5) };
}
