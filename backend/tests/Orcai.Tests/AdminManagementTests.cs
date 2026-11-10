using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Orcai.Application;
using Orcai.Infrastructure;

namespace Orcai.Tests;

public sealed class AdminManagementTests
{
    private static async Task<string> SignIn(AiHarness h, string name)
    {
        var login = await h.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(name + "@example.com", "senha-segura-123456"));
        login.EnsureSuccessStatusCode();
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;
        h.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth.AccessToken;
    }
    private static async Task BecomeAdmin(AiHarness h, string name)
    {
        await CatalogTests.Register(h.Client, name);
        await h.WithDb(db => db.Users.Where(x => x.Email == name + "@example.com").ExecuteUpdateAsync(s => s.SetProperty(x => x.IsAdmin, true)));
        await SignIn(h, name);
    }
    private static async Task<JsonElement> FindUser(AiHarness h, string name)
    {
        var page = await h.Client.GetFromJsonAsync<JsonElement>("/api/admin/users?search=" + name);
        return page.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("email").GetString() == name + "@example.com");
    }
    private static Task<HttpResponseMessage> Block(AiHarness h, Guid id, bool blocked) =>
        h.Client.PutAsJsonAsync($"/api/admin/users/{id}/block", new UserBlockRequest(blocked));

    [Fact]
    public async Task StandardUsersCannotManageUsers()
    {
        using var h = new AiHarness();
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync("/api/admin/users")).StatusCode);
        await CatalogTests.Register(h.Client, "padrao");
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Block(h, Guid.NewGuid(), true)).StatusCode);
    }

    [Fact]
    public async Task AdminListsAccountsAcrossBusinessesWithoutSecrets()
    {
        using var h = new AiHarness();
        await CatalogTests.Register(h.Client, "cliente-a");
        await CatalogTests.Register(h.Client, "cliente-b");
        await BecomeAdmin(h, "chefe");

        var response = await h.Client.GetAsync("/api/admin/users");
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("googleSubject", body, StringComparison.OrdinalIgnoreCase);
        var page = JsonDocument.Parse(body).RootElement;
        var accounts = 0;
        await h.WithDb(async db => accounts = await db.Users.CountAsync());
        // PostgreSQL also has the platform owner, created by a migration.
        Assert.True(accounts >= 3);
        Assert.Equal(accounts, page.GetProperty("total").GetInt32());
        // The admin comes first, so the account is easy to find however many users exist.
        Assert.True(page.GetProperty("items")[0].GetProperty("isAdmin").GetBoolean());

        var found = await FindUser(h, "cliente-a");
        Assert.False(found.GetProperty("isAdmin").GetBoolean());
        Assert.Equal("cliente-a", found.GetProperty("businessName").GetString());
        Assert.Equal("essential", found.GetProperty("planCode").GetString());
        Assert.NotEqual(JsonValueKind.Null, found.GetProperty("lastAccessAt").ValueKind);
        var bySearch = await h.Client.GetFromJsonAsync<JsonElement>("/api/admin/users?search=CLIENTE-B");
        Assert.Equal(1, bySearch.GetProperty("total").GetInt32());
        var beyond = await h.Client.GetFromJsonAsync<JsonElement>("/api/admin/users?page=2");
        Assert.Empty(beyond.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task BlockEndsAccessAtOnceAndUnblockRestoresIt()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("bloqueada");
        var stale = await SignIn(h, "bloqueada");
        await BecomeAdmin(h, "chefe-bloqueio");
        var admin = h.Client.DefaultRequestHeaders.Authorization;
        var target = (await FindUser(h, "bloqueada")).GetProperty("id").GetGuid();

        (await Block(h, target, true)).EnsureSuccessStatusCode();

        // A token issued before the block no longer works.
        h.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stale);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync("/api/business")).StatusCode);
        h.Client.DefaultRequestHeaders.Authorization = null;
        // The right password gets an explanation; a wrong one learns nothing about the block.
        var login = await h.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest("bloqueada@example.com", "senha-segura-123456"));
        Assert.Equal(HttpStatusCode.Conflict, login.StatusCode);
        Assert.Contains("bloqueada", await login.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest("bloqueada@example.com", "senha-errada-123456"))).StatusCode);
        await h.WithDb(async db =>
        {
            Assert.False(await db.RefreshTokens.AnyAsync(x => x.UserId == target && x.RevokedAt == null));
            Assert.False((await db.WhatsAppConnections.IgnoreQueryFilters().SingleAsync()).AgentEnabled);
        });

        h.Client.DefaultRequestHeaders.Authorization = admin;
        (await Block(h, target, false)).EnsureSuccessStatusCode();
        h.Client.DefaultRequestHeaders.Authorization = null;
        await SignIn(h, "bloqueada");
        Assert.Equal(HttpStatusCode.OK, (await h.Client.GetAsync("/api/business")).StatusCode);
        // Unblocking gives access back but does not silently start answering customers again.
        await h.WithDb(async db => Assert.False((await db.WhatsAppConnections.IgnoreQueryFilters().SingleAsync()).AgentEnabled));
    }

    [Fact]
    public async Task AdminCannotBeBlockedAndUnknownUserIsNotFound()
    {
        using var h = new AiHarness();
        await BecomeAdmin(h, "chefe-unico");
        var self = (await FindUser(h, "chefe-unico")).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await Block(h, self, true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Block(h, Guid.NewGuid(), true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Client.GetAsync("/api/admin/users")).StatusCode);
    }

    [Fact]
    public async Task AccountWithoutPasswordIsRefusedNotAnError()
    {
        // The AdminUser migration creates the platform admin with an empty hash: Google is its way in.
        using var h = new AiHarness();
        await CatalogTests.Register(h.Client, "sem-senha");
        await h.WithDb(db => db.Users.Where(x => x.Email == "sem-senha@example.com").ExecuteUpdateAsync(s => s.SetProperty(x => x.PasswordHash, "")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest("sem-senha@example.com", "senha-segura-123456"))).StatusCode);
    }

    [Fact]
    public async Task MigrationLeavesOnlyThePlatformOwnerAsAdmin()
    {
        var server = Environment.GetEnvironmentVariable("ORCAI_TEST_POSTGRES");
        if (string.IsNullOrEmpty(server)) return; // Migrations only run on PostgreSQL.
        var options = new DbContextOptionsBuilder<OrcaiDbContext>().UseNpgsql($"{server};Database=orcai_test_{Guid.NewGuid():N}").Options;
        await using var db = new OrcaiDbContext(options, new CurrentTenant());
        try
        {
            var migrator = db.GetService<IMigrator>();
            var all = db.Database.GetMigrations().ToList();
            var target = all.Single(x => x.EndsWith("_AdminManagement"));
            await migrator.MigrateAsync(all[all.IndexOf(target) - 1]);
            // The AdminUser migration already created the owner; add a second admin and a standard user.
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Users" ("Id", "CreatedAt", "Name", "Email", "PasswordHash", "IsAdmin") VALUES
                (gen_random_uuid(), NOW(), 'Outro', 'outro-admin@example.com', '', TRUE),
                (gen_random_uuid(), NOW(), 'Padrao', 'padrao@example.com', '', FALSE);
                """);
            await migrator.MigrateAsync(target);
            var admins = await db.Users.Where(x => x.IsAdmin).Select(x => x.Email).ToListAsync();
            Assert.Equal(["eaglejosue@gmail.com"], admins);
            Assert.Equal(3, await db.Users.CountAsync());
            Assert.False(await db.Users.AnyAsync(x => x.BlockedAt != null));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
