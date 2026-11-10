using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;

namespace Orcai.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    public ApiFactory() { connection.Open(); }
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-only-key-with-at-least-thirty-two-bytes",
            ["ConnectionStrings:Database"] = "Host=unused"
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<OrcaiDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<OrcaiDbContext>>();
            services.AddDbContext<OrcaiDbContext>(o => o.UseSqlite(connection));
        });
    }
    public HttpClient CreateReadyClient()
    {
        var client = CreateClient();
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Database.EnsureCreated();
        return client;
    }
    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) connection.Dispose(); }
}
public sealed class FoundationTests
{
    private static async Task<AuthResponse> Register(HttpClient client, string email, string business)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Pessoa Teste", email, "uma-senha-segura-2026", business));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }
    private static void Authenticate(HttpClient client, AuthResponse auth) => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

    [Fact]
    public async Task RegisterLoginAndUpdateBusiness()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        var auth = await Register(client, "OWNER@EXAMPLE.COM", "Minha empresa");
        Authenticate(client, auth);
        var business = await client.GetFromJsonAsync<BusinessResponse>("/api/business");
        Assert.Equal("Minha empresa", business!.Name);
        var update = await client.PutAsJsonAsync("/api/business", new UpdateBusinessRequest("Novo nome", null, "owner@example.com", null, null, null, "São Paulo"));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("owner@example.com", "uma-senha-segura-2026"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var scope = factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Users.SingleAsync();
        Assert.NotEqual("uma-senha-segura-2026", user.PasswordHash);
        Assert.Equal("owner@example.com", user.Email);
    }
    [Fact]
    public async Task RefreshCookieRotatesAndLogoutRevokesSession()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        var auth = await Register(client, "refresh@example.com", "Empresa");
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        var refresh = await client.PostAsync("/api/auth/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var refreshed = await refresh.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(refreshed);
        Assert.NotEqual(auth.AccessToken, refreshed!.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/auth/refresh", null)).StatusCode);
    }
    [Fact]
    public async Task ReusedRefreshTokenRevokesOtherSessions()
    {
        using var factory = new ApiFactory();
        using var setup = factory.CreateReadyClient();
        using var first = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var second = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var registration = await first.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Pessoa Teste", "reuse@example.com", "uma-senha-segura-2026", "Empresa"));
        var firstCookie = registration.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        var login = await second.PostAsJsonAsync("/api/auth/login", new LoginRequest("reuse@example.com", "uma-senha-segura-2026"));
        var secondCookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var rotate = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        rotate.Headers.Add("Cookie", firstCookie);
        Assert.Equal(HttpStatusCode.OK, (await first.SendAsync(rotate)).StatusCode);
        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        replay.Headers.Add("Cookie", firstCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.SendAsync(replay)).StatusCode);
        using var other = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        other.Headers.Add("Cookie", secondCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.SendAsync(other)).StatusCode);
    }
    [Fact]
    public async Task AnonymousAndInvalidTokensCannotReadBusiness()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/business")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/business")).StatusCode);
    }
    [Fact]
    public async Task WrongPasswordIsRejected()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await Register(client, "owner@example.com", "Empresa");
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("owner@example.com", "wrong-password"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
    [Fact]
    public async Task DuplicateEmailAndWeakPasswordAreRejected()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await Register(client, "owner@example.com", "Empresa");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Teste", "OWNER@example.com", "uma-senha-segura-2026", "Outra"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Teste", "other@example.com", "short", "Outra"))).StatusCode);
    }
    [Fact]
    public async Task TenantComesFromOwnerAndCannotBeOverriddenByPayload()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        var first = await Register(client, "a@example.com", "Empresa A");
        Authenticate(client, first);
        var a = await client.GetFromJsonAsync<BusinessResponse>("/api/business");
        var second = await Register(client, "b@example.com", "Empresa B");
        Authenticate(client, second);
        var response = await client.PutAsJsonAsync("/api/business", new { name = "B atualizada", businessId = a!.Id, ownerId = a.Id });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Authenticate(client, first);
        Assert.Equal("Empresa A", (await client.GetFromJsonAsync<BusinessResponse>("/api/business"))!.Name);
        Authenticate(client, second);
        Assert.Equal("B atualizada", (await client.GetFromJsonAsync<BusinessResponse>("/api/business"))!.Name);
    }
    [Fact]
    public async Task TenantQueriesAndWritesAreIsolated()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        var tenant = new CurrentTenant();
        var options = new DbContextOptionsBuilder<OrcaiDbContext>().UseSqlite(connection).Options;
        using var db = new OrcaiDbContext(options, tenant);
        await db.Database.EnsureCreatedAsync();
        var userA = new User { Email = "a@example.com" }; var userB = new User { Email = "b@example.com" };
        var a = new Business { OwnerId = userA.Id }; var b = new Business { OwnerId = userB.Id };
        db.AddRange(userA, userB, a, b); await db.SaveChangesAsync();
        tenant.BusinessId = a.Id;
        db.Customers.Add(new Customer { BusinessId = a.Id, Name = "Cliente A" }); await db.SaveChangesAsync();
        tenant.BusinessId = b.Id;
        Assert.Empty(await db.Customers.ToListAsync());
        db.Customers.Add(new Customer { BusinessId = a.Id, Name = "Tentativa" });
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear(); tenant.BusinessId = null;
        Assert.Empty(await db.Customers.ToListAsync());
        Assert.Empty(await db.Businesses.ToListAsync());
    }
    [Fact]
    public async Task DatabaseRejectsCrossTenantRelationships()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
        var tenant = new CurrentTenant();
        using var db = new OrcaiDbContext(new DbContextOptionsBuilder<OrcaiDbContext>().UseSqlite(connection).Options, tenant);
        await db.Database.EnsureCreatedAsync();
        var userA = new User { Email = "a@example.com" }; var userB = new User { Email = "b@example.com" };
        var a = new Business { OwnerId = userA.Id }; var b = new Business { OwnerId = userB.Id };
        db.AddRange(userA, userB, a, b); await db.SaveChangesAsync();
        tenant.BusinessId = a.Id; var customer = new Customer { BusinessId = a.Id, Name = "Cliente A" };
        db.Customers.Add(customer); await db.SaveChangesAsync();
        tenant.BusinessId = b.Id;
        db.Quotes.Add(new Quote { BusinessId = b.Id, CustomerId = customer.Id, Number = "ORC-000001" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
    [Fact]
    public void PublicTokensUseIndependentRandomValues()
    {
        var first = new Quote(); var second = new Quote();
        Assert.Equal(64, first.PublicToken.Length);
        Assert.NotEqual(first.PublicToken, second.PublicToken);
        Assert.DoesNotContain(first.Id.ToString(), first.PublicToken);
    }
}
