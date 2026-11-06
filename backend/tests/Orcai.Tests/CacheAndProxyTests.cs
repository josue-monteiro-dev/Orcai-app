using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Infrastructure;
using StackExchange.Redis;

namespace Orcai.Tests;

public sealed class CacheAndProxyTests
{
    private const string Secret = "segredo-do-proxy-de-teste";

    private sealed class BrokenRedis : IDistributedCache
    {
        private static Exception Down() => new RedisConnectionException(ConnectionFailureType.SocketFailure, "Redis fora do ar");
        public byte[]? Get(string key) => throw Down();
        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => throw Down();
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw Down();
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => throw Down();
        public void Refresh(string key) => throw Down();
        public Task RefreshAsync(string key, CancellationToken token = default) => throw Down();
        public void Remove(string key) => throw Down();
        public Task RemoveAsync(string key, CancellationToken token = default) => throw Down();
    }

    private static WebApplicationFactory<Program> With(ApiFactory root, Action<IServiceCollection> services, string? secret = null)
    {
        root.CreateReadyClient().Dispose();
        return root.WithWebHostBuilder(builder =>
        {
            if (secret != null) builder.UseSetting("Proxy:SharedSecret", secret);
            builder.ConfigureTestServices(services);
        });
    }

    private static async Task BecomeAdmin(WebApplicationFactory<Program> factory, HttpClient client, string name)
    {
        await CatalogTests.Register(client, name);
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Users.Where(x => x.Email == name + "@example.com").ExecuteUpdateAsync(s => s.SetProperty(x => x.IsAdmin, true));
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(name + "@example.com", "senha-segura-123456"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<AuthResponse>())!.AccessToken);
    }

    private static PlanRequest Essential(decimal price) => new("essential", "Essencial", "Plano de teste", null, price, 50, 0, 0, false, true, 1, null, null);

    private static async Task<decimal> PublicPrice(HttpClient client)
    {
        var plans = await client.GetFromJsonAsync<JsonElement>("/api/public/plans");
        return plans.EnumerateArray().Single(x => x.GetProperty("code").GetString() == "essential").GetProperty("monthlyPrice").GetDecimal();
    }

    private static async Task PlanEditShowsAtOnce(WebApplicationFactory<Program> factory, string admin)
    {
        using var client = factory.CreateClient();
        await BecomeAdmin(factory, client, admin);
        Assert.Equal(24.90m, await PublicPrice(client));
        (await client.PutAsJsonAsync("/api/admin/plans/essential", Essential(31.50m))).EnsureSuccessStatusCode();
        Assert.Equal(31.50m, await PublicPrice(client));
    }

    [Fact]
    public async Task AdminEditReachesTheNextRead()
    {
        using var root = new ApiFactory(); root.CreateReadyClient().Dispose();
        await PlanEditShowsAtOnce(root, "admin-cache");
    }

    [Fact]
    public async Task PublicListIsServedFromCacheUntilAnEditClearsIt()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        Assert.Equal(24.90m, await PublicPrice(client));
        using (var scope = root.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Plans.Where(x => x.Code == "essential").ExecuteUpdateAsync(s => s.SetProperty(x => x.MonthlyPrice, 99m));
        // Changed behind the service's back: proof the read did not reach the database.
        Assert.Equal(24.90m, await PublicPrice(client));
    }

    [Fact]
    public async Task BusinessSettingsDoNotCrossTenantsAndApplyAtOnce()
    {
        using var root = new ApiFactory(); using var a = root.CreateReadyClient(); using var b = root.CreateClient();
        await CatalogTests.Register(a, "empresa-a"); await CatalogTests.Register(b, "empresa-b");
        var customer = await (await a.PostAsJsonAsync("/api/customers", new CustomerRequest("Cliente", null, null, null, null, null, null))).Content.ReadFromJsonAsync<JsonElement>();
        var settings = await a.GetFromJsonAsync<JsonElement>("/api/business/settings");
        var body = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(settings.GetRawText())!;
        var edited = body.ToDictionary(x => x.Key, x => (object)x.Value);
        edited["defaultQuoteValidityDays"] = 21;
        (await a.PutAsJsonAsync("/api/business/settings", edited)).EnsureSuccessStatusCode();
        var quote = await (await a.PostAsJsonAsync("/api/quotes", new QuoteRequest(customer.GetProperty("id").GetGuid(), Orcai.Domain.BusinessDate.Today.AddDays(1), 0, null, [new QuoteItemRequest(null, "X", 1, 10, 0)]))).Content.ReadFromJsonAsync<JsonElement>();
        var copy = await (await a.PostAsync($"/api/quotes/{quote.GetProperty("id").GetGuid()}/duplicate", null)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Orcai.Domain.BusinessDate.Today.AddDays(21), DateOnly.Parse(copy.GetProperty("expirationDate").GetString()!));
        Assert.Equal(7, (await b.GetFromJsonAsync<JsonElement>("/api/business/settings")).GetProperty("defaultQuoteValidityDays").GetInt32());
    }

    [Fact]
    public async Task ApiKeepsWorkingWithRedisDown()
    {
        using var root = new ApiFactory();
        using var factory = With(root, services => { services.RemoveAll<IDistributedCache>(); services.AddSingleton<IDistributedCache, BrokenRedis>(); });
        await PlanEditShowsAtOnce(factory, "admin-sem-redis");
    }

    [Fact]
    public async Task ApiKeepsWorkingWithRedisUnreachable()
    {
        using var root = new ApiFactory();
        using var factory = With(root, services =>
        {
            services.RemoveAll<IDistributedCache>();
            services.AddStackExchangeRedisCache(o => { o.InstanceName = "orcai:"; o.ConfigurationOptions = CacheSetup.Options("127.0.0.1:1"); });
        });
        await PlanEditShowsAtOnce(factory, "admin-redis-inacessivel");
    }

    [Fact]
    public async Task BlockEndsAccessEvenWithRedisDown()
    {
        using var root = new ApiFactory();
        using var factory = With(root, services => { services.RemoveAll<IDistributedCache>(); services.AddSingleton<IDistributedCache, BrokenRedis>(); });
        using var target = factory.CreateClient(); using var admin = factory.CreateClient();
        await CatalogTests.Register(target, "alvo");
        Assert.Equal(HttpStatusCode.OK, (await target.GetAsync("/api/business")).StatusCode);
        await BecomeAdmin(factory, admin, "chefe");
        var page = await admin.GetFromJsonAsync<JsonElement>("/api/admin/users?search=alvo");
        var id = page.GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"/api/admin/users/{id}/block", new UserBlockRequest(true))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await target.GetAsync("/api/business")).StatusCode);
    }

    /// <summary>Set ORCAI_TEST_REDIS (host:port) to run against a real server.</summary>
    [Fact]
    public async Task EntriesReachRedisAndEditsClearThem()
    {
        var server = Environment.GetEnvironmentVariable("ORCAI_TEST_REDIS");
        if (string.IsNullOrEmpty(server)) return;
        var prefix = "orcai-test-" + Guid.NewGuid().ToString("N") + ":";
        using var root = new ApiFactory();
        using var factory = With(root, services =>
        {
            services.RemoveAll<IDistributedCache>();
            services.AddStackExchangeRedisCache(o => { o.InstanceName = prefix; o.ConfigurationOptions = CacheSetup.Options(server); });
        });
        await PlanEditShowsAtOnce(factory, "admin-redis-real");
        await using var redis = await ConnectionMultiplexer.ConnectAsync(server);
        var database = redis.GetDatabase();
        Assert.True(await database.KeyExistsAsync(prefix + CacheEntries.PublicPlans));
        Assert.Contains(redis.GetServers()[0].Keys(pattern: prefix + "user-access:*"), _ => true);
        // A second API instance finds what the first one stored, and the edit made there.
        using var client = factory.CreateClient();
        Assert.Equal(31.50m, await PublicPrice(client));
    }

    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9")]
    [InlineData("203.0.113.9:51234", "203.0.113.9")]
    [InlineData("2001:db8::1", "2001:db8::1")]
    [InlineData("[2001:db8::1]:51234", "2001:db8::1")]
    [InlineData("nao-e-ip", null)]
    [InlineData("", null)]
    public void ClientAddressAcceptsWhatAppServiceSends(string value, string? expected) =>
        Assert.Equal(expected, TrustedProxy.ParseAddress(value)?.ToString());

    private static async Task<HttpStatusCode> Login(HttpClient client, string? secret, string ip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new LoginRequest("ninguem@example.com", "senha-errada-123456")) };
        if (secret != null) request.Headers.Add(TrustedProxy.SecretHeader, secret);
        request.Headers.Add(TrustedProxy.ClientIpHeader, ip);
        return (await client.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task LimitCountsEachClientBehindTheProxy()
    {
        using var root = new ApiFactory();
        using var factory = With(root, _ => { }, Secret);
        using var client = factory.CreateClient();
        for (var i = 0; i < 10; i++) Assert.Equal(HttpStatusCode.Unauthorized, await Login(client, Secret, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Login(client, Secret, "203.0.113.1"));
        // Someone else behind the same proxy is not locked out.
        Assert.Equal(HttpStatusCode.Unauthorized, await Login(client, Secret, "203.0.113.2"));
    }

    [Theory]
    [InlineData("segredo-errado")]
    [InlineData(null)]
    public async Task DirectCallerCannotChooseItsAddress(string? secret)
    {
        using var root = new ApiFactory();
        using var factory = With(root, _ => { }, Secret);
        using var client = factory.CreateClient();
        for (var i = 0; i < 10; i++) Assert.Equal(HttpStatusCode.Unauthorized, await Login(client, secret, "198.51.100." + i));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Login(client, secret, "198.51.100.99"));
    }

    [Theory]
    [InlineData(Secret, true)]
    [InlineData("segredo-errado", false)]
    public async Task SessionCookieIsSecureOnlyWhenTheProxyVouchesForHttps(string secret, bool secure)
    {
        using var root = new ApiFactory();
        using var factory = With(root, _ => { }, Secret);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register") { Content = JsonContent.Create(new RegisterRequest("Teste", "cookie@example.com", "senha-segura-123456", "Cookie")) };
        request.Headers.Add(TrustedProxy.SecretHeader, secret);
        request.Headers.Add(TrustedProxy.ClientProtoHeader, "https");
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var cookie = response.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("orcai_refresh"));
        Assert.Equal(secure, cookie.Contains("secure", StringComparison.OrdinalIgnoreCase));
    }
}
