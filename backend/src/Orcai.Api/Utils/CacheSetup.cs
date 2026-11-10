using Azure.Identity;
using Microsoft.Extensions.Caching.Hybrid;
using StackExchange.Redis;
namespace Orcai.Api.Utils;

public static class CacheSetup
{
    /// <summary>
    /// Memory first, Redis behind it when configured. Redis is optional: without it, or while it is down,
    /// each read goes to the database, so it must never make a request fail or wait long.
    /// </summary>
    public static IServiceCollection AddOrcaiCache(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHybridCache(o =>
        {
            o.MaximumPayloadBytes = 4 * 1024 * 1024;
            o.DefaultEntryOptions = new HybridCacheEntryOptions { Expiration = TimeSpan.FromMinutes(5), LocalCacheExpiration = TimeSpan.FromMinutes(1) };
        });
        var connectionString = configuration["Redis:ConnectionString"];
        var endpoint = configuration["Redis:Endpoint"];
        if (string.IsNullOrWhiteSpace(connectionString) && string.IsNullOrWhiteSpace(endpoint)) return services;
        services.AddStackExchangeRedisCache(o =>
        {
            o.InstanceName = "orcai:";
            o.ConnectionMultiplexerFactory = () => Connect(connectionString, endpoint);
        });
        return services;
    }

    public static ConfigurationOptions Options(string configuration)
    {
        var options = ConfigurationOptions.Parse(configuration);
        options.AbortOnConnectFail = false;
        options.ConnectTimeout = 3000;
        options.AsyncTimeout = 1000;
        options.SyncTimeout = 1000;
        // While disconnected, fail at once and read the database instead of queueing requests.
        options.BacklogPolicy = BacklogPolicy.FailFast;
        return options;
    }

    private static async Task<IConnectionMultiplexer> Connect(string? connectionString, string? endpoint)
    {
        if (!string.IsNullOrWhiteSpace(connectionString)) return await ConnectionMultiplexer.ConnectAsync(Options(connectionString));
        // Azure Managed Redis: TLS and Entra ID through the app identity, with access keys turned off.
        var options = Options(endpoint!);
        options.Ssl = true;
        await options.ConfigureForAzureWithTokenCredentialAsync(new DefaultAzureCredential());
        return await ConnectionMultiplexer.ConnectAsync(options);
    }
}
