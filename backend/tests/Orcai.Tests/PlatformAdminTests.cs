using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;
using Orcai.Infrastructure.Services;

namespace Orcai.Tests;

/// <summary>As in ClinicOS: the owner's account is always platform admin and every other business lands in its CRM.</summary>
public sealed class PlatformAdminTests : IDisposable
{
    private const string Password = "uma-senha-segura-2026";
    private readonly ApiFactory factory = new();
    private readonly HttpClient client;

    public PlatformAdminTests()
    {
        client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Database.EnsureCreated();
    }

    public void Dispose() { client.Dispose(); factory.Dispose(); }

    private async Task<AuthResponse> Register(string email, string business)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Pessoa", email, Password, business));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    private async Task<T> WithDb<T>(Func<OrcaiDbContext, Task<T>> read)
    {
        using var scope = factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<OrcaiDbContext>());
    }

    [Fact]
    public async Task OwnerAccountIsAlwaysAdminAndCannotBeBlocked()
    {
        Assert.True((await Register("EagleJosue@Gmail.com", "JKLG Labs")).IsAdmin);
        Assert.False((await Register("outra@example.com", "Outra")).IsAdmin);

        // Even if the flag is lost, the next sign-in restores it.
        await WithDb(db => db.Users.Where(x => x.Email == "eaglejosue@gmail.com").ExecuteUpdateAsync(s => s.SetProperty(x => x.IsAdmin, false)));
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("eaglejosue@gmail.com", Password));
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.True(auth.IsAdmin);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var owner = await WithDb(db => db.Users.Where(x => x.Email == "eaglejosue@gmail.com").Select(x => x.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/admin/users/{owner}/block", new { blocked = true })).StatusCode);
    }

    [Fact]
    public async Task NewBusinessesBecomeCustomersWithAnOpportunityInTheAdminCrm()
    {
        var admin = await Register("eaglejosue@gmail.com", "JKLG Labs");
        await Register("cliente@example.com", "Refrigeração Bebedouro");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var customers = await client.GetFromJsonAsync<JsonElement>("/api/customers");
        var customer = Assert.Single(customers.EnumerateArray());
        Assert.Equal("Refrigeração Bebedouro", customer.GetProperty("name").GetString());
        Assert.Equal("cliente@example.com", customer.GetProperty("email").GetString());

        var lead = await WithDb(db => db.Leads.IgnoreQueryFilters().SingleAsync());
        Assert.Equal((PlatformAdmin.LeadTitle, LeadStage.New), (lead.Title, lead.Stage));

        // The client's own CRM stays empty: only the platform admin collects businesses.
        var clientBusiness = await WithDb(db => db.Businesses.IgnoreQueryFilters().Where(x => x.Name == "Refrigeração Bebedouro").Select(x => x.Id).SingleAsync());
        Assert.Equal(0, await WithDb(db => db.Customers.IgnoreQueryFilters().CountAsync(x => x.BusinessId == clientBusiness)));

        // Paying wins the opportunity; running again changes nothing else.
        var clients = factory.Services.GetRequiredService<PlatformClients>();
        await clients.Paid(clientBusiness, default);
        await clients.Ensure(clientBusiness, default);
        Assert.Equal(LeadStage.Won, (await WithDb(db => db.Leads.IgnoreQueryFilters().SingleAsync())).Stage);
        Assert.Equal(1, await WithDb(db => db.Customers.IgnoreQueryFilters().CountAsync()));
    }

    [Fact]
    public async Task AdminListsAccountsInPagesAndEditsPersonAndBusiness()
    {
        var admin = await Register("eaglejosue@gmail.com", "JKLG Labs");
        await Register("conta1@example.com", "Empresa 1");
        await Register("conta2@example.com", "Empresa 2");
        // Registration is rate limited, so the rest of the page goes straight to the database.
        await WithDb(async db =>
        {
            db.Users.AddRange(Enumerable.Range(3, 9).Select(i => new User { Name = $"Conta {i}", Email = $"conta{i}@example.com", PasswordHash = "x" }));
            db.Users.Add(new User { Name = "Ocupado", Email = "ocupado@example.com", PasswordHash = "x" });
            return await db.SaveChangesAsync();
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);

        var page = await client.GetFromJsonAsync<JsonElement>("/api/admin/users?page=2&pageSize=10");
        Assert.Equal((13, 10, 3), (page.GetProperty("total").GetInt32(), page.GetProperty("pageSize").GetInt32(), page.GetProperty("items").GetArrayLength()));

        var id = await WithDb(db => db.Users.Where(x => x.Email == "conta1@example.com").Select(x => x.Id).SingleAsync());
        var edit = await client.PutAsJsonAsync($"/api/admin/users/{id}", new AdminAccountRequest("Maria Silva", "Maria@Exemplo.com", "Clima Bebedouro",
            "12.345.678/0001-90", "contato@clima.com", "(17) 3342-0000", "17999990000", "Rua A, 10 - Bebedouro/SP"));
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var row = (await client.GetFromJsonAsync<JsonElement>("/api/admin/users?search=clima")).GetProperty("items")[0];
        Assert.Equal("maria@exemplo.com", row.GetProperty("email").GetString());
        Assert.Equal("Clima Bebedouro", row.GetProperty("businessName").GetString());
        Assert.Equal("17999990000", row.GetProperty("businessWhatsApp").GetString());
        Assert.Equal("Rua A, 10 - Bebedouro/SP", row.GetProperty("businessAddress").GetString());

        // Another account's e-mail and the owner's e-mail are refused; the business name is required.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/admin/users/{id}", new AdminAccountRequest("Maria", "ocupado@example.com", "Clima", null, null, null, null, null))).StatusCode);
        var owner = await WithDb(db => db.Users.Where(x => x.Email == "eaglejosue@gmail.com").Select(x => x.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/admin/users/{owner}", new AdminAccountRequest("Josué", "outro@gmail.com", "JKLG Labs", null, null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/admin/users/{id}", new AdminAccountRequest("Maria", "maria@exemplo.com", " ", null, null, null, null, null))).StatusCode);

        // Only the platform admin edits accounts.
        var other = await (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("conta2@example.com", Password))).Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other!.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/admin/users/{id}", new AdminAccountRequest("X", "x@example.com", "X", null, null, null, null, null))).StatusCode);
    }

    [Fact]
    public async Task BusinessesCreatedBeforeTheAdminAreAddedBySync()
    {
        await Register("antiga@example.com", "Empresa Antiga");
        await Register("eaglejosue@gmail.com", "JKLG Labs");
        Assert.Equal(0, await WithDb(db => db.Customers.IgnoreQueryFilters().CountAsync()));

        var clients = factory.Services.GetRequiredService<PlatformClients>();
        await clients.SyncAll(default);
        await clients.SyncAll(default);
        var customer = await WithDb(db => db.Customers.IgnoreQueryFilters().SingleAsync());
        Assert.Equal("Empresa Antiga", customer.Name);
        Assert.NotNull(customer.PlatformBusinessId);
    }
}
