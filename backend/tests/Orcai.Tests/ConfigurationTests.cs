using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;

namespace Orcai.Tests;

public sealed class ConfigurationTests
{
    private static PlanRequest Plan(string code, decimal price = 49.90m, int whatsApp = 500, bool active = true) =>
        new(code, "Plano " + code, "Descrição", null, price, 100, 50, whatsApp, true, active, 5, ConfigurationSeed.DefaultModelId, ConfigurationSeed.DefaultModelId);

    private static async Task BecomeAdmin(AiHarness h, string name)
    {
        await CatalogTests.Register(h.Client, name);
        await h.WithDb(db => db.Users.Where(x => x.Email == name + "@example.com").ExecuteUpdateAsync(s => s.SetProperty(x => x.IsAdmin, true)));
        var login = await h.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(name + "@example.com", "senha-segura-123456"));
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;
        h.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
    }

    private static PlatformSettingsRequest Platform(JsonElement x, string? agentPrompt = null, string? handoff = null, string? version = null) => new(
        x.GetProperty("quoteMessagePrompt").GetString()!,
        agentPrompt ?? x.GetProperty("agentPrompt").GetString()!,
        handoff ?? x.GetProperty("handoffMessage").GetString()!,
        version ?? x.GetProperty("whatsAppGraphApiVersion").GetString(),
        x.GetProperty("agentQuietSeconds").GetInt32(),
        x.GetProperty("agentBurstWaitSeconds").GetInt32(),
        x.GetProperty("agentHistorySize").GetInt32(),
        x.GetProperty("agentCatalogSize").GetInt32(),
        x.GetProperty("agentMaxAttempts").GetInt32(),
        x.GetProperty("agentMaxQuotesPerDay").GetInt32(),
        x.GetProperty("agentKnowledgeEntries").GetInt32(),
        x.GetProperty("usdToBrl").GetDecimal());

    private static BusinessSettingsRequest Preferences(int validity = 7, int stale = 24, int noResponse = 7, string template = "Olá {cliente}: {link}", string agent = "Bia", string tone = "descontraído") =>
        new(validity, null, template, agent, tone, stale, noResponse, 180, 90, 2, 24);

    [Fact]
    public async Task PublicPlansComeFromTheDatabaseWithoutInternalFields()
    {
        using var h = new AiHarness();
        var plans = await h.Client.GetFromJsonAsync<JsonElement>("/api/public/plans"); // No login.
        var essential = plans.EnumerateArray().Single(x => x.GetProperty("code").GetString() == "essential");
        Assert.Equal(24.90m, essential.GetProperty("monthlyPrice").GetDecimal());
        Assert.Equal(79.90m, plans.EnumerateArray().Single(x => x.GetProperty("code").GetString() == "agent").GetProperty("monthlyPrice").GetDecimal());
        Assert.False(essential.TryGetProperty("messageModelId", out _));

        await BecomeAdmin(h, "admin-precos");
        var agent = await h.Client.GetFromJsonAsync<JsonElement>("/api/admin/plans");
        Assert.Equal(2, agent.GetArrayLength());
        var update = Plan("agent", 89.90m, 950) with { Name = "Agente" };
        (await h.Client.PutAsJsonAsync("/api/admin/plans/agent", update)).EnsureSuccessStatusCode();

        // A new price needs no deploy: it shows on the next request, for visitors and for businesses.
        plans = await h.Client.GetFromJsonAsync<JsonElement>("/api/public/plans");
        Assert.Equal(89.90m, plans.EnumerateArray().Single(x => x.GetProperty("code").GetString() == "agent").GetProperty("monthlyPrice").GetDecimal());
        var overview = await h.Client.GetFromJsonAsync<JsonElement>("/api/plan");
        Assert.Equal(89.90m, overview.GetProperty("upgrade").GetProperty("monthlyPrice").GetDecimal());
        Assert.Equal(24.90m, overview.GetProperty("monthlyPrice").GetDecimal());
    }

    [Fact]
    public async Task OnlyAdminsManagePlatformConfiguration()
    {
        using var h = new AiHarness();
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync("/api/admin/plans")).StatusCode);
        await CatalogTests.Register(h.Client, "comum");
        foreach (var url in new[] { "/api/admin/plans", "/api/admin/models", "/api/admin/settings", "/api/admin/usage" })
            Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PostAsJsonAsync("/api/admin/plans", Plan("hack", 0))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PutAsJsonAsync("/api/admin/plans/essential", Plan("essential", 0))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.DeleteAsync("/api/admin/plans/agent")).StatusCode);
    }

    [Fact]
    public async Task PlansAreManagedSafely()
    {
        using var h = new AiHarness();
        await BecomeAdmin(h, "admin-planos");
        Assert.Equal(HttpStatusCode.Created, (await h.Client.PostAsJsonAsync("/api/admin/plans", Plan("pro"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync("/api/admin/plans", Plan("pro"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync("/api/admin/plans", Plan("Código Ruim"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync("/api/admin/plans", Plan("caro", -1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync("/api/admin/plans", Plan("pago", whatsApp: 1001))).StatusCode); // Above Meta's free tier.
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync("/api/admin/plans", Plan("semodelo") with { AgentModelId = Guid.NewGuid() })).StatusCode);

        // The plan new accounts start on must always exist.
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.DeleteAsync("/api/admin/plans/essential")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PutAsJsonAsync("/api/admin/plans/essential", Plan("essential", active: false))).StatusCode);

        var business = await h.BusinessId("admin-planos");
        Assert.Equal(HttpStatusCode.OK, (await h.Client.PutAsJsonAsync($"/api/admin/businesses/{business}/plan", new BusinessPlanRequest("pro"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PutAsJsonAsync($"/api/admin/businesses/{business}/plan", new BusinessPlanRequest("inexistente"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.DeleteAsync("/api/admin/plans/pro")).StatusCode); // In use.

        // Deactivated: leaves the public list, but the business on it keeps working.
        (await h.Client.PutAsJsonAsync("/api/admin/plans/pro", Plan("pro", active: false))).EnsureSuccessStatusCode();
        Assert.DoesNotContain((await h.Client.GetFromJsonAsync<JsonElement>("/api/public/plans")).EnumerateArray(), x => x.GetProperty("code").GetString() == "pro");
        Assert.Equal("pro", (await h.Client.GetFromJsonAsync<JsonElement>("/api/plan")).GetProperty("planCode").GetString());

        (await h.Client.PutAsJsonAsync($"/api/admin/businesses/{business}/plan", new BusinessPlanRequest("essential"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await h.Client.DeleteAsync("/api/admin/plans/pro")).StatusCode);
    }

    [Fact]
    public async Task ModelPricesAndChoiceComeFromTheDatabase()
    {
        using var h = new AiHarness();
        await CatalogTests.Register(h.Client, "modelo-empresa");
        var customer = await h.Client.PostAsJsonAsync("/api/customers", new CustomerRequest("Ana", null, null, null, null, null, null));
        var customerId = (await customer.Content.ReadFromJsonAsync<Customer>())!.Id;
        var created = await h.Client.PostAsJsonAsync("/api/quotes", new QuoteRequest(customerId, BusinessDate.Today.AddDays(9), 0, null, [new QuoteItemRequest(null, "X", 1, 10, 0)]));
        var quote = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await h.Client.PostAsync($"/api/quotes/{quote}/send", null)).EnsureSuccessStatusCode();

        await BecomeAdmin(h, "admin-modelos");
        var response = await h.Client.PostAsJsonAsync("/api/admin/models", new AiModelRequest("modelo-barato", "Barato", 1, 0.5m, 2, true, 2));
        response.EnsureSuccessStatusCode();
        var model = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync("/api/admin/models", new AiModelRequest("modelo-barato", "Outro", 1, 1, 1, true, 3))).StatusCode);
        var essential = Plan("essential", 24.90m, 0) with { MessageModelId = model, AgentModelId = null, IncludesAgent = false };
        (await h.Client.PutAsJsonAsync("/api/admin/plans/essential", essential)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.DeleteAsync("/api/admin/models/" + model)).StatusCode); // In use.

        // Later price edits must not rewrite what was already recorded.
        h.Ai.Responses.Enqueue(FakeAi.Text("Total de R$ 10,00 {{link}}"));
        await CatalogTests.Login(h.Client, "modelo-empresa");
        (await h.Client.PostAsJsonAsync($"/api/quotes/{quote}/ai-message", new QuoteMessageRequest(null))).EnsureSuccessStatusCode();
        Assert.Equal("modelo-barato", h.Ai.Requests.Single().Model);
        await h.WithDb(async db => Assert.Equal(0.0011m, (await db.AiUsageRecords.IgnoreQueryFilters().SingleAsync()).EstimatedCostUsd)); // (800 x 1 + 200 x 0.5 + 100 x 2) / 1,000,000

        // A plan without a usable model has AI off, and the user is told.
        await BecomeAdmin(h, "admin-modelos2");
        (await h.Client.PutAsJsonAsync("/api/admin/models/" + model, new AiModelRequest("modelo-barato", "Barato", 1, 0.5m, 2, false, 2))).EnsureSuccessStatusCode();
        await CatalogTests.Login(h.Client, "modelo-empresa");
        Assert.False((await h.Client.GetFromJsonAsync<JsonElement>("/api/plan")).GetProperty("aiAvailable").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync($"/api/quotes/{quote}/ai-message", new QuoteMessageRequest(null))).StatusCode);
    }

    [Fact]
    public async Task AgentUsesPromptsAndKnowledgeFromTheDatabase()
    {
        using var h = new AiHarness();
        await BecomeAdmin(h, "admin-prompt");
        var settings = await h.Client.GetFromJsonAsync<JsonElement>("/api/admin/settings");
        Assert.DoesNotContain("sk-", settings.GetRawText());
        (await h.Client.PutAsJsonAsync("/api/admin/settings", Platform(settings, "PROMPT NOVO de {empresa} por {agente} em tom {tom}", "Chamando alguém de {empresa}.", "v50.0"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PutAsJsonAsync("/api/admin/settings", Platform(settings, version: "latest"))).StatusCode);
        await h.WithDb(async db => Assert.Equal("v50.0", (await db.PlatformSettings.SingleAsync()).WhatsAppGraphApiVersion));

        await h.ConnectAgent("empresa-prompt");
        (await h.Client.PutAsJsonAsync("/api/business/settings", Preferences())).EnsureSuccessStatusCode();
        (await h.Client.PostAsJsonAsync("/api/knowledge", new KnowledgeRequest("Horário", "Seg a sex, das 8h às 18h"))).EnsureSuccessStatusCode();

        await h.Webhook("Oi", "wamid.1");
        h.Ai.Responses.Enqueue(FakeAi.Tool("handoff_to_human", """{"reason":"Pediu pessoa"}"""));
        await h.Process();

        var instructions = h.Ai.Requests.Single().Instructions;
        Assert.Contains("PROMPT NOVO de empresa-prompt por Bia em tom descontraído", instructions);
        Assert.Contains("Horário: Seg a sex, das 8h às 18h", instructions);
        Assert.Contains("Pintura", instructions); // The catalog is always there, whatever the prompt says.
        Assert.Equal("Chamando alguém de empresa-prompt.", Assert.Single(h.WhatsApp.Sent).Text);
    }

    [Fact]
    public async Task BusinessPreferencesApplyAndStayIsolated()
    {
        using var h = new AiHarness();
        await CatalogTests.Register(h.Client, "preferencias-a");
        Assert.Equal(7, (await h.Client.GetFromJsonAsync<JsonElement>("/api/business/settings")).GetProperty("defaultQuoteValidityDays").GetInt32()); // Defaults, no row yet.
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PutAsJsonAsync("/api/business/settings", Preferences(template: "Sem o link"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PutAsJsonAsync("/api/business/settings", Preferences(validity: 0))).StatusCode);
        (await h.Client.PutAsJsonAsync("/api/business/settings", Preferences(validity: 30, stale: 1, noResponse: 1))).EnsureSuccessStatusCode();
        (await h.Client.PutAsJsonAsync("/api/business/settings", Preferences(validity: 30, stale: 1, noResponse: 1))).EnsureSuccessStatusCode(); // Saving twice updates the same row.
        var knowledge = await h.Client.PostAsJsonAsync("/api/knowledge", new KnowledgeRequest("Área", "Zona sul"));
        var entry = (await knowledge.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync("/api/knowledge", new KnowledgeRequest(" ", "x"))).StatusCode);

        // Duplicating a quote uses the business's validity.
        var customer = await h.Client.PostAsJsonAsync("/api/customers", new CustomerRequest("Ana", null, null, null, null, null, null));
        var customerId = (await customer.Content.ReadFromJsonAsync<Customer>())!.Id;
        var created = await h.Client.PostAsJsonAsync("/api/quotes", new QuoteRequest(customerId, BusinessDate.Today.AddDays(3), 0, null, [new QuoteItemRequest(null, "X", 1, 10, 0)]));
        var quote = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var duplicate = await h.Client.PostAsync($"/api/quotes/{quote}/duplicate", null);
        duplicate.EnsureSuccessStatusCode();
        Assert.Equal(BusinessDate.Today.AddDays(30), DateOnly.Parse((await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("expirationDate").GetString()!));

        // CRM thresholds follow the preference: an hour-old lead is stale at 1 hour.
        (await h.Client.PostAsync($"/api/quotes/{quote}/send", null)).EnsureSuccessStatusCode();
        await h.WithDb(async db =>
        {
            await db.Leads.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, DateTime.UtcNow.AddHours(-2)));
            await db.Quotes.IgnoreQueryFilters().Where(x => x.Id == quote).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, DateTime.UtcNow.AddDays(-2)));
        });
        Assert.True((await h.Client.GetFromJsonAsync<JsonElement>("/api/crm/leads"))[0].GetProperty("isStale").GetBoolean());
        Assert.Equal(1, (await h.Client.GetFromJsonAsync<JsonElement>("/api/crm/summary")).GetProperty("withoutNextAction").GetInt32());

        await CatalogTests.Register(h.Client, "preferencias-b");
        Assert.Equal(7, (await h.Client.GetFromJsonAsync<JsonElement>("/api/business/settings")).GetProperty("defaultQuoteValidityDays").GetInt32());
        Assert.Equal(0, (await h.Client.GetFromJsonAsync<JsonElement>("/api/knowledge")).GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await h.Client.PutAsJsonAsync("/api/knowledge/" + entry, new KnowledgeRequest("Hack", "x"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await h.Client.DeleteAsync("/api/knowledge/" + entry)).StatusCode);
    }

    [Fact]
    public async Task AgentLimitsFromTheDatabaseApply()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("limites");
        await h.WithDb(db => db.PlatformSettings.ExecuteUpdateAsync(s => s.SetProperty(x => x.AgentHistorySize, 1).SetProperty(x => x.AgentMaxAttempts, 1)));
        await h.Webhook("Primeira", "wamid.1");
        h.Ai.Responses.Enqueue(FakeAi.Text("Olá"));
        await h.Process();
        await h.Webhook("Segunda", "wamid.2");
        await h.Process(); // No queued response: this attempt fails, and one attempt is the limit.

        Assert.Equal("Segunda", Assert.Single(h.Ai.Requests[1].Input).Text);
        var inbox = await h.Client.GetFromJsonAsync<JsonElement>("/api/notifications");
        Assert.Contains(inbox.GetProperty("items").EnumerateArray(), x => x.GetProperty("type").GetString() == "AgentHandoff");
    }
}
