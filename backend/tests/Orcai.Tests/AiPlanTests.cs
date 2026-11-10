using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;

namespace Orcai.Tests;

public sealed class FakeAi : IAiClient
{
    public bool IsConfigured { get; set; } = true;
    public Queue<AiResponse> Responses { get; } = new();
    public List<AiRequest> Requests { get; } = [];
    public static AiUsage Usage => new("modelo-teste", 1000, 200, 100);
    public static AiResponse Text(string text) => new(text, null, Usage);
    public static AiResponse Tool(string name, string arguments) => new(null, new AiToolCall(name, arguments), Usage);
    public Task<AiResponse> Complete(AiRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        return Responses.Count > 0 ? Task.FromResult(Responses.Dequeue()) : throw new AiUnavailableException("Sem resposta de teste.");
    }
}

public sealed class FakeWhatsApp : IWhatsAppClient
{
    public List<(string PhoneId, string Token, string To, string Text)> Sent { get; } = [];
    public int FailNext { get; set; }
    public bool RejectVerify { get; set; }
    public Task<string?> Verify(string phoneNumberId, string token, CancellationToken ct) =>
        RejectVerify ? throw new WhatsAppSendException("Recusado") : Task.FromResult<string?>("+55 11 4000-0000");
    public Task<string?> SendText(string phoneNumberId, string token, string to, string text, CancellationToken ct)
    {
        if (FailNext > 0) { FailNext--; throw new WhatsAppSendException("Falha simulada"); }
        Sent.Add((phoneNumberId, token, to, text));
        return Task.FromResult<string?>("wamid.out." + Sent.Count);
    }
}

/// <summary>API with fake providers. Everything between the HTTP edge and the provider clients is real.</summary>
public sealed class AiHarness : IDisposable
{
    private const string AppSecret = "segredo-do-app-de-teste";
    private const string PhoneId = "1000";
    private readonly ApiFactory root = new();
    private readonly WebApplicationFactory<Program> factory;
    public FakeAi Ai { get; } = new();
    public FakeWhatsApp WhatsApp { get; } = new();
    public HttpClient Client { get; }

    public AiHarness()
    {
        factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:AppSecret", AppSecret);
            builder.UseSetting("WhatsApp:WebhookVerifyToken", "token-de-verificacao");
            builder.UseSetting("Security:TokenEncryptionKey", "chave-de-teste-com-pelo-menos-32-caracteres");
            builder.UseSetting("Frontend:Origin", "https://orcai.test");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAiClient>();
                services.RemoveAll<IWhatsAppClient>();
                services.AddSingleton<IAiClient>(Ai);
                services.AddSingleton<IWhatsAppClient>(WhatsApp);
                if (PostgresBase is { Length: > 0 })
                {
                    services.RemoveAll<DbContextOptions<OrcaiDbContext>>();
                    services.RemoveAll<IDbContextOptionsConfiguration<OrcaiDbContext>>();
                    services.AddDbContext<OrcaiDbContext>(o => o.UseNpgsql($"{PostgresBase};Database=orcai_test_{database}"));
                }
            });
        });
        Client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        if (PostgresBase is { Length: > 0 }) db.Database.Migrate(); else db.Database.EnsureCreated();
        // Small limits and no burst wait, so the tests reach every boundary quickly.
        db.Plans.Where(x => x.Code == Plan.DefaultCode).ExecuteUpdate(u => u.SetProperty(x => x.MonthlyAiMessages, 2));
        db.Plans.Where(x => x.Code == "agent").ExecuteUpdate(u => u.SetProperty(x => x.MonthlyAgentConversations, 2).SetProperty(x => x.MonthlyWhatsAppMessages, 6));
        db.PlatformSettings.ExecuteUpdate(u => u.SetProperty(x => x.AgentQuietSeconds, 0));
    }

    /// <summary>Set ORCAI_TEST_POSTGRES to run these tests on PostgreSQL, through the real migrations, in a database per test.</summary>
    private static string? PostgresBase => Environment.GetEnvironmentVariable("ORCAI_TEST_POSTGRES");
    private readonly string database = Guid.NewGuid().ToString("N");

    public async Task<Guid> BusinessId(string name)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        return await db.Businesses.IgnoreQueryFilters().Where(x => x.Name == name).Select(x => x.Id).SingleAsync();
    }

    public async Task WithDb(Func<OrcaiDbContext, Task> action)
    {
        using var scope = factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<OrcaiDbContext>());
        // Tests change rows behind the services, which is what normally clears the cache.
        await scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync("*");
    }

    public async Task SetPlan(string businessName, string plan) =>
        await WithDb(async db =>
        {
            await db.Businesses.IgnoreQueryFilters().Where(x => x.Name == businessName).ExecuteUpdateAsync(s => s.SetProperty(x => x.PlanCode, plan));
        });

    public async Task<Guid> ConnectAgent(string name, string phoneId = PhoneId)
    {
        await CatalogTests.Register(Client, name);
        await SetPlan(name, "agent");
        var response = await Client.PutAsJsonAsync("/api/whatsapp/connection", new WhatsAppConnectionRequest(phoneId, "token-da-meta", true, "Atendemos em São Paulo."));
        response.EnsureSuccessStatusCode();
        var product = await Client.PostAsJsonAsync("/api/products", new ProductRequest("Pintura", null, "m2", 50));
        product.EnsureSuccessStatusCode();
        return (await product.Content.ReadFromJsonAsync<ProductService>())!.Id;
    }

    public Task<HttpResponseMessage> Webhook(string text, string id, string from = "5511999998888", string phoneId = PhoneId, string name = "Ana Souza", string? secret = null, string type = "text")
    {
        var message = type == "text"
            ? (object)new { from, id, type, text = new { body = text } }
            : new { from, id, type };
        return Post(JsonSerializer.Serialize(new
        {
            entry = new[]
            {
                new { changes = new[] { new { field = "messages", value = new { metadata = new { phone_number_id = phoneId }, contacts = new[] { new { profile = new { name } } }, messages = new[] { message } } } } }
            }
        }), secret ?? AppSecret);
    }

    public Task<HttpResponseMessage> Post(string body, string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/whatsapp") { Content = new ByteArrayContent(bytes) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), bytes)).ToLowerInvariant());
        return Client.SendAsync(request);
    }

    public async Task Process()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAgentInbox>().ProcessDue(default);
    }

    public async Task<Guid> OnlyCustomerId() => (await Client.GetFromJsonAsync<JsonElement>("/api/customers"))[0].GetProperty("id").GetGuid();
    public void Dispose()
    {
        if (PostgresBase is { Length: > 0 })
        {
            using var scope = factory.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Database.EnsureDeleted();
        }
        Client.Dispose();
        factory.Dispose();
        root.Dispose();
    }
}

public sealed class AiPlanTests
{
    private static async Task<(Guid Id, string Token)> SentQuote(HttpClient client, decimal price = 500)
    {
        var customer = await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Maria Oliveira Santos", "123.456.789-00", "maria@example.com", null, null, null, "Observação interna"));
        var customerId = (await customer.Content.ReadFromJsonAsync<Customer>())!.Id;
        var created = await client.PostAsJsonAsync("/api/quotes", new QuoteRequest(customerId, BusinessDate.Today.AddDays(30), 0, null, [new QuoteItemRequest(null, "Serviço", 1, price, 0)]));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var sent = await client.PostAsync($"/api/quotes/{id}/send", null);
        return (id, (await sent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("publicToken").GetString()!);
    }

    [Fact]
    public async Task EssentialPlanWritesMessageWithServerLinkAndSendsOnlyNeededData()
    {
        using var h = new AiHarness();
        await CatalogTests.Register(h.Client, "essencial");
        var (id, token) = await SentQuote(h.Client);
        h.Ai.Responses.Enqueue(FakeAi.Text("Olá Maria! Segue seu orçamento de R$ 500,00: {{link}}"));

        var response = await h.Client.PostAsJsonAsync($"/api/quotes/{id}/ai-message", new QuoteMessageRequest("formal"));

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("https://orcai.test/q/" + token, body.GetProperty("message").GetString());
        Assert.DoesNotContain("{{link}}", body.GetProperty("message").GetString());
        Assert.Equal(1, body.GetProperty("remaining").GetInt32());
        var prompt = h.Ai.Requests.Single().Input.Single().Text;
        Assert.Contains("Maria", prompt);
        Assert.DoesNotContain("Oliveira", prompt);
        Assert.DoesNotContain("123.456", prompt);
        Assert.DoesNotContain("maria@example.com", prompt);
        Assert.DoesNotContain("Observação interna", prompt);
        Assert.DoesNotContain(token, prompt);
    }

    [Fact]
    public async Task EssentialPlanRefusesInventedAmountsAndEnforcesQuota()
    {
        using var h = new AiHarness();
        await CatalogTests.Register(h.Client, "cota");
        var (id, _) = await SentQuote(h.Client);
        var url = $"/api/quotes/{id}/ai-message";

        h.Ai.Responses.Enqueue(FakeAi.Text("Fechamos por R$ 100,00! {{link}}"));
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync(url, new QuoteMessageRequest(null))).StatusCode);
        h.Ai.Responses.Enqueue(FakeAi.Text("Orçamento de R$ 500,00"));
        var appended = await h.Client.PostAsJsonAsync(url, new QuoteMessageRequest(null));
        appended.EnsureSuccessStatusCode(); // The link is added even if the model forgets it.
        Assert.Contains("/q/", (await appended.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("message").GetString());

        // Both calls were charged by the provider, so both count against the limit of 2.
        var blocked = await h.Client.PostAsJsonAsync(url, new QuoteMessageRequest(null));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(2, h.Ai.Requests.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PostAsJsonAsync(url, new QuoteMessageRequest("rude"))).StatusCode);

        var plan = await h.Client.GetFromJsonAsync<JsonElement>("/api/plan");
        Assert.Equal("essential", plan.GetProperty("planCode").GetString());
        Assert.Equal(2, plan.GetProperty("aiMessagesUsed").GetInt32());
    }

    [Fact]
    public async Task AiUnavailableAndDraftQuoteFailClearly()
    {
        using var h = new AiHarness();
        await CatalogTests.Register(h.Client, "indisponivel");
        var (id, _) = await SentQuote(h.Client);
        h.Ai.IsConfigured = false;
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync($"/api/quotes/{id}/ai-message", new QuoteMessageRequest(null))).StatusCode);
        h.Ai.IsConfigured = true;
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync($"/api/quotes/{id}/ai-message", new QuoteMessageRequest(null))).StatusCode); // Provider down: no queued response.

        var customerId = await h.OnlyCustomerId();
        var draft = await h.Client.PostAsJsonAsync("/api/quotes", new QuoteRequest(customerId, BusinessDate.Today.AddDays(5), 0, null, [new QuoteItemRequest(null, "X", 1, 10, 0)]));
        var draftId = (await draft.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync($"/api/quotes/{draftId}/ai-message", new QuoteMessageRequest(null))).StatusCode);
    }

    [Fact]
    public async Task WhatsAppConnectionRequiresAgentPlanValidTokenAndUniqueNumber()
    {
        using var h = new AiHarness();
        await CatalogTests.Register(h.Client, "conexao-a");
        var request = new WhatsAppConnectionRequest("1000", "token-secreto", true, null);
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PutAsJsonAsync("/api/whatsapp/connection", request)).StatusCode);

        await h.SetPlan("conexao-a", "agent");
        h.WhatsApp.RejectVerify = true;
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PutAsJsonAsync("/api/whatsapp/connection", request)).StatusCode);
        h.WhatsApp.RejectVerify = false;
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.PutAsJsonAsync("/api/whatsapp/connection", request with { AccessToken = null })).StatusCode);
        var saved = await h.Client.PutAsJsonAsync("/api/whatsapp/connection", request);
        saved.EnsureSuccessStatusCode();

        // The token never comes back and is not stored in clear text.
        Assert.DoesNotContain("token-secreto", await saved.Content.ReadAsStringAsync());
        Assert.DoesNotContain("token-secreto", await h.Client.GetStringAsync("/api/plan"));
        await h.WithDb(async db => Assert.DoesNotContain("token-secreto", (await db.WhatsAppConnections.IgnoreQueryFilters().SingleAsync()).EncryptedToken));

        // Settings change without resending the token.
        Assert.Equal(HttpStatusCode.OK, (await h.Client.PutAsJsonAsync("/api/whatsapp/connection", request with { AccessToken = null, AgentEnabled = false })).StatusCode);

        await CatalogTests.Register(h.Client, "conexao-b");
        await h.SetPlan("conexao-b", "agent");
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PutAsJsonAsync("/api/whatsapp/connection", request)).StatusCode);
    }

    [Fact]
    public async Task WebhookVerifiesSignatureAndToken()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("assinatura");
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Webhook("Olá", "wamid.1", secret: "segredo-errado")).StatusCode);
        await h.WithDb(async db => Assert.Empty(await db.ConversationMessages.IgnoreQueryFilters().Where(x => x.Direction == MessageDirection.Inbound).ToListAsync()));

        var challenge = await h.Client.GetAsync("/api/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=token-de-verificacao&hub.challenge=abc");
        Assert.Equal("abc", await challenge.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync("/api/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=errado&hub.challenge=abc")).StatusCode);
    }

    [Fact]
    public async Task AgentCreatesQuoteAtCatalogPriceAndSendsIt()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("agente");
        (await h.Webhook("Quanto fica pintar 10 m2?", "wamid.1")).EnsureSuccessStatusCode();
        (await h.Webhook("Quanto fica pintar 10 m2?", "wamid.1")).EnsureSuccessStatusCode(); // Meta redelivers.
        h.Ai.Responses.Enqueue(FakeAi.Tool("create_quote", """{"items":[{"product":1,"quantity":10}]}"""));

        await h.Process();

        var sent = Assert.Single(h.WhatsApp.Sent);
        Assert.Equal("token-da-meta", sent.Token);
        Assert.Equal("5511999998888", sent.To);
        Assert.Contains("500,00", sent.Text);
        Assert.Contains("https://orcai.test/q/", sent.Text);
        var quotes = await h.Client.GetFromJsonAsync<JsonElement>("/api/quotes");
        Assert.Equal(500, quotes[0].GetProperty("total").GetDecimal());
        Assert.Equal("Sent", quotes[0].GetProperty("status").GetString());

        var customer = await h.Client.GetFromJsonAsync<JsonElement>("/api/customers");
        Assert.Equal("Ana Souza", customer[0].GetProperty("name").GetString());
        var lead = (await h.Client.GetFromJsonAsync<JsonElement>("/api/crm/leads"))[0];
        Assert.Equal("Proposal", lead.GetProperty("stage").GetString());
        var thread = await h.Client.GetFromJsonAsync<JsonElement>("/api/conversations/" + customer[0].GetProperty("id").GetGuid());
        Assert.Contains(thread.GetProperty("messages").EnumerateArray(), x => x.GetProperty("isAgent").GetBoolean());
        Assert.Contains("Atendemos em São Paulo.", h.Ai.Requests.Single().Instructions);
        Assert.Contains("Pintura", h.Ai.Requests.Single().Instructions);

        await h.Process(); // Nothing left to answer.
        Assert.Single(h.WhatsApp.Sent);
        var plan = await h.Client.GetFromJsonAsync<JsonElement>("/api/plan");
        Assert.Equal(1, plan.GetProperty("agentConversationsUsed").GetInt32());
    }

    [Fact]
    public async Task ExistingCustomerIsFoundDespiteMissingNinthDigit()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("nono-digito");
        await h.Client.PostAsJsonAsync("/api/customers", new CustomerRequest("Carlos", null, null, null, "(11) 99999-8888", null, null));
        (await h.Webhook("Oi", "wamid.1", from: "551199998888", name: "Outro Nome")).EnsureSuccessStatusCode();
        var customers = await h.Client.GetFromJsonAsync<JsonElement>("/api/customers");
        Assert.Equal(1, customers.GetArrayLength());
        Assert.Equal("Carlos", customers[0].GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("""{"items":[{"product":99,"quantity":1}]}""")] // Not in the catalog.
    [InlineData("""{"items":[{"product":1,"quantity":-5}]}""")]
    [InlineData("""{"items":[]}""")]
    [InlineData("não é json")]
    public async Task InvalidQuoteFromModelGoesToHumanWithoutQuote(string arguments)
    {
        using var h = new AiHarness();
        await h.ConnectAgent("invalido");
        await h.Webhook("Quero orçamento", "wamid.1");
        h.Ai.Responses.Enqueue(FakeAi.Tool("create_quote", arguments));

        await h.Process();

        Assert.Empty(await h.Client.GetFromJsonAsync<JsonElement[]>("/api/quotes") ?? []);
        Assert.Contains("uma pessoa", Assert.Single(h.WhatsApp.Sent).Text);
        var thread = await h.Client.GetFromJsonAsync<JsonElement>("/api/conversations/" + await h.OnlyCustomerId());
        Assert.True(thread.GetProperty("whatsApp").GetProperty("agentPaused").GetBoolean());
        var inbox = await h.Client.GetFromJsonAsync<JsonElement>("/api/notifications");
        Assert.Contains(inbox.GetProperty("items").EnumerateArray(), x => x.GetProperty("type").GetString() == "AgentHandoff");
    }

    [Fact]
    public async Task FreeTextWithInventedPriceIsHeldBack()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("preco");
        await h.Webhook("Faz por quanto?", "wamid.1");
        h.Ai.Responses.Enqueue(FakeAi.Text("Faço por R$ 10,00 pra você!"));

        await h.Process();

        Assert.DoesNotContain("10,00", Assert.Single(h.WhatsApp.Sent).Text);
    }

    [Fact]
    public async Task CatalogPriceInFreeTextIsAllowedAndConversationContinues()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("preco-ok");
        await h.Webhook("Quanto é o m2?", "wamid.1");
        h.Ai.Responses.Enqueue(FakeAi.Text("A pintura custa R$ 50,00 por m2. Quantos m2?"));
        await h.Process();
        Assert.Contains("50,00", Assert.Single(h.WhatsApp.Sent).Text);

        await h.Webhook("20", "wamid.2");
        h.Ai.Responses.Enqueue(FakeAi.Text("Certo!"));
        await h.Process();
        var history = h.Ai.Requests[1].Input;
        Assert.Equal(["user", "assistant", "user"], history.Select(x => x.Role));
        Assert.Equal("20", history[2].Text);
    }

    [Fact]
    public async Task FailedSendRetriesWithoutSecondQuoteOrModelCall()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("retentativa");
        await h.Webhook("Orçamento de 2 m2", "wamid.1");
        h.Ai.Responses.Enqueue(FakeAi.Tool("create_quote", """{"items":[{"product":1,"quantity":2}]}"""));
        h.WhatsApp.FailNext = 1;

        await h.Process();
        Assert.Empty(h.WhatsApp.Sent);
        await h.WithDb(db => db.ConversationMessages.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.AgentRetryAt, (DateTime?)null)));
        await h.Process();

        Assert.Single(h.WhatsApp.Sent);
        Assert.Single(h.Ai.Requests);
        Assert.Equal(1, (await h.Client.GetFromJsonAsync<JsonElement>("/api/quotes")).GetArrayLength());
    }

    [Fact]
    public async Task RepeatedFailuresAlertTheOwner()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("falhas");
        await h.Webhook("Oi", "wamid.1");
        for (var i = 0; i < 3; i++) // The fake has no queued response: every model call fails.
        {
            await h.Process();
            await h.WithDb(db => db.ConversationMessages.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.AgentRetryAt, (DateTime?)null)));
        }
        await h.Process();
        Assert.Equal(3, h.Ai.Requests.Count);
        Assert.Empty(h.WhatsApp.Sent);
        var inbox = await h.Client.GetFromJsonAsync<JsonElement>("/api/notifications");
        Assert.Contains(inbox.GetProperty("items").EnumerateArray(), x => x.GetProperty("type").GetString() == "AgentHandoff");
    }

    [Fact]
    public async Task HumanTakesOverAndCanReleaseToAgent()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("humano");
        await h.Webhook("Oi", "wamid.1");
        var customer = await h.OnlyCustomerId();

        // The person's reply cancels the pending answer and pauses the agent.
        (await h.Client.PostAsJsonAsync($"/api/whatsapp/{customer}/send", new WhatsAppSendRequest("Olá, sou o João."))).EnsureSuccessStatusCode();
        await h.Process();
        Assert.Empty(h.Ai.Requests);
        Assert.Equal("Olá, sou o João.", Assert.Single(h.WhatsApp.Sent).Text);

        await h.Webhook("Obrigada", "wamid.2");
        await h.Process();
        Assert.Empty(h.Ai.Requests);
        var inbox = await h.Client.GetFromJsonAsync<JsonElement>("/api/notifications");
        Assert.Contains(inbox.GetProperty("items").EnumerateArray(), x => x.GetProperty("type").GetString() == "WhatsAppMessage");

        (await h.Client.PostAsync($"/api/whatsapp/{customer}/release", null)).EnsureSuccessStatusCode();
        await h.Webhook("Mais uma dúvida", "wamid.3");
        h.Ai.Responses.Enqueue(FakeAi.Text("Claro!"));
        await h.Process();
        Assert.Single(h.Ai.Requests);
    }

    [Fact]
    public async Task ManualSendOutsideWindowIsRefused()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("janela");
        await h.Webhook("Oi", "wamid.1");
        var customer = await h.OnlyCustomerId();
        await h.WithDb(db => db.ConversationStates.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.LastInboundAt, DateTime.UtcNow.AddHours(-25))));

        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync($"/api/whatsapp/{customer}/send", new WhatsAppSendRequest("Oi"))).StatusCode);
        var thread = await h.Client.GetFromJsonAsync<JsonElement>("/api/conversations/" + customer);
        Assert.False(thread.GetProperty("whatsApp").GetProperty("windowOpen").GetBoolean());
    }

    [Fact]
    public async Task QuotaExceededHandsOffButOngoingConversationContinues()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("limite");
        foreach (var (phone, id) in new[] { ("5511911111111", "a"), ("5511922222222", "b") })
        {
            await h.Webhook("Oi", id, from: phone, name: "Cliente " + id);
            h.Ai.Responses.Enqueue(FakeAi.Text("Olá!"));
            await h.Process();
        }
        Assert.Equal(2, h.Ai.Requests.Count);

        await h.Webhook("Oi", "c", from: "5511933333333", name: "Cliente c");
        await h.Process();
        Assert.Equal(2, h.Ai.Requests.Count); // New conversation over the limit: no model call.
        Assert.Contains("uma pessoa", h.WhatsApp.Sent.Last().Text);

        await h.Webhook("De novo", "a2", from: "5511911111111", name: "Cliente a");
        h.Ai.Responses.Enqueue(FakeAi.Text("Claro."));
        await h.Process();
        Assert.Equal(3, h.Ai.Requests.Count); // Already counted today: keeps going.
    }

    [Fact]
    public async Task NothingLeavesThroughMetaAboveTheFreeCap()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("gratis");
        for (var i = 0; i < 6; i++)
        {
            await h.Webhook("Oi " + i, "wamid." + i);
            h.Ai.Responses.Enqueue(FakeAi.Text("Olá!"));
            await h.Process();
        }
        Assert.Equal(6, h.WhatsApp.Sent.Count);
        var customer = await h.OnlyCustomerId();

        // A log of a message sent from the user's own app costs nothing and does not count.
        await h.Webhook("Oi 7", "wamid.7");
        await h.Process();
        Assert.Equal(6, h.WhatsApp.Sent.Count); // Not even a handoff text.
        Assert.Equal(6, h.Ai.Requests.Count); // And no model call for a reply that could not go out.
        await h.Webhook("Oi 8", "wamid.8");
        await h.Process();

        var inbox = await h.Client.GetFromJsonAsync<JsonElement>("/api/notifications");
        Assert.Single(inbox.GetProperty("items").EnumerateArray(), x => x.GetProperty("title").GetString() == "Limite de mensagens atingido");
        Assert.Equal(HttpStatusCode.Conflict, (await h.Client.PostAsJsonAsync($"/api/whatsapp/{customer}/send", new WhatsAppSendRequest("Oi"))).StatusCode);
        Assert.Equal(6, h.WhatsApp.Sent.Count);
        var thread = await h.Client.GetFromJsonAsync<JsonElement>("/api/conversations/" + customer);
        Assert.True(thread.GetProperty("whatsApp").GetProperty("quotaReached").GetBoolean());

        (await h.Client.PostAsJsonAsync($"/api/conversations/{customer}/messages", new ConversationMessageRequest(MessageDirection.Outbound, MessageChannel.WhatsApp, "Pelo app", null))).EnsureSuccessStatusCode();
        var plan = await h.Client.GetFromJsonAsync<JsonElement>("/api/plan");
        Assert.Equal(6, plan.GetProperty("whatsAppMessagesUsed").GetInt32());
        Assert.Equal(79.90m, plan.GetProperty("monthlyPrice").GetDecimal());
    }

    [Fact]
    public async Task AgentStopsOnEssentialPlanAndNumbersRouteToTheirOwnBusiness()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("empresa-a", "1000");
        await h.ConnectAgent("empresa-b", "2000");
        await h.Webhook("Mensagem para B", "wamid.b", phoneId: "2000");
        Assert.Equal("Ana Souza", (await h.Client.GetFromJsonAsync<JsonElement>("/api/customers"))[0].GetProperty("name").GetString());
        await h.WithDb(async db => Assert.Equal(await db.Businesses.IgnoreQueryFilters().Where(x => x.Name == "empresa-b").Select(x => x.Id).SingleAsync(),
            (await db.Customers.IgnoreQueryFilters().SingleAsync()).BusinessId));

        // Unknown number: accepted by the endpoint, stored nowhere.
        (await h.Webhook("Quem?", "wamid.x", phoneId: "9999")).EnsureSuccessStatusCode();
        await h.WithDb(async db => Assert.Single(await db.ConversationMessages.IgnoreQueryFilters().Where(x => x.Direction == MessageDirection.Inbound).ToListAsync()));

        await h.SetPlan("empresa-b", "essential");
        await h.Process();
        Assert.Empty(h.Ai.Requests);
        Assert.Empty(h.WhatsApp.Sent);
    }

    [Fact]
    public async Task AdminSeesCostPerPlanAndChangesPlansOthersCannot()
    {
        using var h = new AiHarness();
        await h.ConnectAgent("custo-agente");
        await h.Webhook("Oi", "wamid.1");
        h.Ai.Responses.Enqueue(FakeAi.Text("Olá!"));
        await h.Process();

        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.GetAsync("/api/admin/usage")).StatusCode);
        var target = await h.BusinessId("custo-agente");
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Client.PutAsJsonAsync($"/api/admin/businesses/{target}/plan", new BusinessPlanRequest("essential"))).StatusCode);

        await CatalogTests.Register(h.Client, "plataforma");
        await h.WithDb(db => db.Users.Where(x => x.Email == "plataforma@example.com").ExecuteUpdateAsync(s => s.SetProperty(x => x.IsAdmin, true)));
        var login = await h.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest("plataforma@example.com", "senha-segura-123456"));
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.True(auth.IsAdmin);
        h.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var usage = await h.Client.GetFromJsonAsync<JsonElement>("/api/admin/usage");
        var agent = usage.GetProperty("plans").EnumerateArray().Single(x => x.GetProperty("planCode").GetString() == "agent");
        Assert.Equal(1, agent.GetProperty("businesses").GetInt32());
        Assert.Equal(1, agent.GetProperty("agentConversations").GetInt32());
        // (800 x 2 + 200 x 2 + 100 x 10) / 1,000,000, at the seeded model prices.
        Assert.Equal(0.003m, agent.GetProperty("estimatedCostUsd").GetDecimal());
        Assert.Equal(79.90m, agent.GetProperty("listRevenueBrl").GetDecimal());
        var essential = usage.GetProperty("plans").EnumerateArray().Single(x => x.GetProperty("planCode").GetString() == "essential");
        Assert.Equal(0m, essential.GetProperty("estimatedCostUsd").GetDecimal());

        Assert.Equal(HttpStatusCode.OK, (await h.Client.PutAsJsonAsync($"/api/admin/businesses/{target}/plan", new BusinessPlanRequest("essential"))).StatusCode);
        await h.WithDb(async db => Assert.Equal("essential", (await db.Businesses.IgnoreQueryFilters().SingleAsync(x => x.Id == target)).PlanCode));
        Assert.Equal(HttpStatusCode.NotFound, (await h.Client.PutAsJsonAsync($"/api/admin/businesses/{Guid.NewGuid()}/plan", new BusinessPlanRequest("agent"))).StatusCode);
    }

    [Theory]
    [InlineData("Total de R$ 500,00.", true)]
    [InlineData("Total de R$500,00.", true)]
    [InlineData("Total de R$ 1.500,00", false)]
    [InlineData("Sem valores", true)]
    [InlineData("R$ 500,00 ou R$ 450,00", false)]
    public void AmountGuardAcceptsOnlyKnownValues(string text, bool expected) =>
        Assert.Equal(expected, AiGuards.OnlyKnownAmounts(text, [500m]));

    [Theory]
    [InlineData("(11) 99999-8888", "5511999998888", true)]
    [InlineData("11999998888", "551199998888", true)]
    [InlineData("1133334444", "551133334444", true)]
    [InlineData("11999998888", "11888887777", false)]
    [InlineData("", "", false)]
    public void PhoneComparisonIgnoresCountryCodeAndNinthDigit(string a, string b, bool expected) =>
        Assert.Equal(expected, PhoneNumbers.Same(a, b));
}
