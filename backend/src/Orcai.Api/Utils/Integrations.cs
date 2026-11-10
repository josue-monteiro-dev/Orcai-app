using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api.Utils;

/// <summary>OpenAI Responses API. Function tools on reasoning models require this endpoint. Prompts are not stored by the provider.</summary>
public sealed class OpenAiClient(HttpClient http, IConfiguration configuration) : IAiClient
{
    private string? Key => configuration["OpenAI:ApiKey"];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Key);

    public async Task<AiResponse> Complete(AiRequest request, CancellationToken ct)
    {
        if (!IsConfigured) throw new AiUnavailableException("OpenAI não configurada.");
        var body = new Dictionary<string, object?>
        {
            ["model"] = request.Model,
            ["instructions"] = request.Instructions,
            ["input"] = request.Input.Select(x => new { role = x.Role, content = x.Text }),
            ["max_output_tokens"] = request.MaxOutputTokens,
            ["store"] = false
        };
        if (request.Tools is { Count: > 0 })
            body["tools"] = request.Tools.Select(x => new { type = "function", name = x.Name, description = x.Description, parameters = x.Parameters, strict = true });
        using var message = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/responses") { Content = JsonContent.Create(body) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
        try
        {
            using var response = await http.SendAsync(message, ct);
            if (!response.IsSuccessStatusCode) throw new AiUnavailableException($"OpenAI respondeu HTTP {(int)response.StatusCode}.");
            using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
            return Parse(document.RootElement, request.Model);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or KeyNotFoundException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new AiUnavailableException("Falha ao consultar a OpenAI.", exception);
        }
    }

    private static AiResponse Parse(JsonElement root, string model)
    {
        string? text = null;
        AiToolCall? call = null;
        foreach (var item in root.GetProperty("output").EnumerateArray())
        {
            var type = item.GetProperty("type").GetString();
            if (type == "function_call" && call == null)
                call = new AiToolCall(item.GetProperty("name").GetString()!, item.GetProperty("arguments").GetString()!);
            else if (type == "message")
                foreach (var part in item.GetProperty("content").EnumerateArray())
                    if (part.GetProperty("type").GetString() == "output_text") text += part.GetProperty("text").GetString();
        }
        var usage = root.GetProperty("usage");
        var input = usage.GetProperty("input_tokens").GetInt32();
        var output = usage.GetProperty("output_tokens").GetInt32();
        var cached = usage.TryGetProperty("input_tokens_details", out var details) && details.TryGetProperty("cached_tokens", out var tokens) ? tokens.GetInt32() : 0;
        return new AiResponse(text, call, new AiUsage(model, input, cached, output));
    }
}

public sealed class MetaWhatsAppClient(HttpClient http, IConfigProvider config) : IWhatsAppClient
{
    /// <summary>Meta error for a free-form message outside the 24-hour customer service window.</summary>
    private const int WindowClosedCode = 131047;
    private async Task<string> Version(CancellationToken ct)
    {
        var version = (await config.Platform(ct)).WhatsAppGraphApiVersion;
        return string.IsNullOrEmpty(version) ? throw new WhatsAppSendException("Versão da API da Meta não configurada.") : version;
    }

    public async Task<string?> Verify(string phoneNumberId, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://graph.facebook.com/{await Version(ct)}/{phoneNumberId}?fields=display_phone_number");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var document = await Execute(request, ct);
        return document.RootElement.TryGetProperty("display_phone_number", out var display) ? display.GetString() : null;
    }

    public async Task<string?> SendText(string phoneNumberId, string token, string to, string text, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://graph.facebook.com/{await Version(ct)}/{phoneNumberId}/messages")
        {
            Content = JsonContent.Create(new { messaging_product = "whatsapp", to, type = "text", text = new { preview_url = true, body = text } })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var document = await Execute(request, ct);
        return document.RootElement.TryGetProperty("messages", out var messages) && messages.GetArrayLength() > 0 ? messages[0].GetProperty("id").GetString() : null;
    }

    private async Task<JsonDocument> Execute(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
            if (response.IsSuccessStatusCode) return document;
            using (document)
            {
                var code = document.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("code", out var value) && value.TryGetInt32(out var number) ? number : 0;
                throw code == WindowClosedCode
                    ? new WhatsAppSendException("Fora da janela de 24 horas da Meta: abra o WhatsApp para falar com este cliente.", true)
                    : new WhatsAppSendException($"A Meta recusou o envio (HTTP {(int)response.StatusCode}).");
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new WhatsAppSendException("Não foi possível falar com a Meta agora.", inner: exception);
        }
    }
}

/// <summary>Encrypts customer tokens at rest with a key kept outside the database.</summary>
public sealed class AesTokenProtector(IConfiguration configuration) : ITokenProtector
{
    private byte[]? Key => configuration["Security:TokenEncryptionKey"] is { Length: >= 32 } secret ? SHA256.HashData(Encoding.UTF8.GetBytes(secret)) : null;
    public bool IsConfigured => Key != null;

    public string Protect(string token)
    {
        var plain = Encoding.UTF8.GetBytes(token);
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        var cipher = new byte[plain.Length];
        using var aes = new AesGcm(Key ?? throw new InvalidOperationException("Chave de criptografia não configurada."), tag.Length);
        aes.Encrypt(nonce, plain, cipher, tag);
        return Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public string Unprotect(string protectedToken)
    {
        var data = Convert.FromBase64String(protectedToken);
        var nonce = data[..AesGcm.NonceByteSizes.MaxSize];
        var tag = data[nonce.Length..(nonce.Length + AesGcm.TagByteSizes.MaxSize)];
        var cipher = data[(nonce.Length + tag.Length)..];
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(Key ?? throw new InvalidOperationException("Chave de criptografia não configurada."), tag.Length);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }
}

public sealed class IntegrationSettings(IConfiguration configuration) : IIntegrationSettings
{
    public string PublicBaseUrl => (configuration["Frontend:Origin"] ?? "http://localhost:5173").TrimEnd('/');
}

/// <summary>Polls for conversations to answer. Safe with several instances: each conversation is claimed through its lease.</summary>
public sealed class AgentWorker(IServiceScopeFactory scopes, IConfiguration configuration, IHostEnvironment environment, ILogger<AgentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("Testing") || !configuration.GetValue("WhatsApp:WorkerEnabled", true)) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IAgentInbox>().ProcessDue(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Agent worker failed; pending messages remain in the database.");
            }
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }
}

/// <summary>
/// Runs <see cref="Orcai.Infrastructure.Services.Lifecycle"/> every 15 minutes. A PostgreSQL advisory lock keeps it to one
/// instance at a time; the steps are idempotent, so a skipped or repeated run does no harm.
/// </summary>
public sealed class LifecycleWorker(IServiceProvider services, IConfiguration configuration, IHostEnvironment environment, ILogger<LifecycleWorker> logger) : BackgroundService
{
    private const long LockKey = 72_310_001;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("Testing") || !configuration.GetValue("Lifecycle:Enabled", true)) return;
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await services.GetRequiredService<Npgsql.NpgsqlDataSource>().OpenConnectionAsync(stoppingToken);
                await using var take = new Npgsql.NpgsqlCommand($"select pg_try_advisory_lock({LockKey})", connection);
                if (await take.ExecuteScalarAsync(stoppingToken) is true)
                {
                    try { await services.GetRequiredService<Orcai.Infrastructure.Services.Lifecycle>().Run(stoppingToken); }
                    finally
                    {
                        await using var release = new Npgsql.NpgsqlCommand($"select pg_advisory_unlock({LockKey})", connection);
                        await release.ExecuteScalarAsync(CancellationToken.None);
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Lifecycle worker failed; it runs again in 15 minutes.");
            }
            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }
}

public static class AiEndpoints
{
    private const int MaxWebhookBytes = 1_048_576;

    public static void MapAiPlans(this WebApplication app)
    {
        app.MapGet("/api/plan", async (IPlanService service, INotificationContext notifications, CancellationToken ct) => (await service.Overview(ct)).ToHttpResult(notifications)).RequireAuthorization();
        app.MapPost("/api/quotes/{id:guid}/ai-message", async (Guid id, QuoteMessageRequest r, IQuoteMessageService service, INotificationContext notifications, CancellationToken ct) => (await service.Generate(id, r, ct)).ToHttpResult(notifications)).RequireAuthorization();

        var whatsApp = app.MapGroup("/api/whatsapp").RequireAuthorization();
        whatsApp.MapPut("/connection", async (WhatsAppConnectionRequest r, IWhatsAppService service, INotificationContext notifications, CancellationToken ct) => (await service.SaveConnection(r, ct)).ToHttpResult(notifications));
        whatsApp.MapDelete("/connection", async (IWhatsAppService service, INotificationContext notifications, CancellationToken ct) => (await service.DeleteConnection(ct)).ToHttpResult(notifications));
        whatsApp.MapPost("/{customerId:guid}/send", async (Guid customerId, WhatsAppSendRequest r, IWhatsAppService service, INotificationContext notifications, CancellationToken ct) => (await service.Send(customerId, r, ct)).ToHttpResult(notifications));
        whatsApp.MapPost("/{customerId:guid}/takeover", async (Guid customerId, IWhatsAppService service, INotificationContext notifications, CancellationToken ct) => (await service.SetAgentPaused(customerId, true, ct)).ToHttpResult(notifications));
        whatsApp.MapPost("/{customerId:guid}/release", async (Guid customerId, IWhatsAppService service, INotificationContext notifications, CancellationToken ct) => (await service.SetAgentPaused(customerId, false, ct)).ToHttpResult(notifications));

        app.MapGet("/api/public/plans", async (IPublicPlanService service, INotificationContext notifications, CancellationToken ct) => (await service.List(ct)).ToHttpResult(notifications)).RequireRateLimiting("public");

        var settings = app.MapGroup("/api/business/settings").RequireAuthorization();
        settings.MapGet("", async (IBusinessConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.GetSettings(ct)).ToHttpResult(notifications));
        settings.MapPut("", async (BusinessSettingsRequest r, IBusinessConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.SaveSettings(r, ct)).ToHttpResult(notifications));

        var knowledge = app.MapGroup("/api/knowledge").RequireAuthorization();
        knowledge.MapGet("", async (IBusinessConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.ListKnowledge(ct)).ToHttpResult(notifications));
        knowledge.MapPost("", async (KnowledgeRequest r, IBusinessConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.CreateKnowledge(r, ct)).ToHttpResult(notifications));
        knowledge.MapPut("/{id:guid}", async (Guid id, KnowledgeRequest r, IBusinessConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateKnowledge(id, r, ct)).ToHttpResult(notifications));
        knowledge.MapDelete("/{id:guid}", async (Guid id, IBusinessConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.DeleteKnowledge(id, ct)).ToHttpResult(notifications));

        var admin = app.MapGroup("/api/admin").RequireAuthorization("Admin");
        admin.MapGet("/users", async (string? search, int? page, int? pageSize, IAdminService service, INotificationContext notifications, CancellationToken ct) => (await service.Users(search, page ?? 1, pageSize ?? 25, ct)).ToHttpResult(notifications));
        admin.MapGet("/metrics", async (IAdminService service, INotificationContext notifications, CancellationToken ct) => (await service.Metrics(ct)).ToHttpResult(notifications));
        admin.MapPut("/users/{id:guid}", async (Guid id, AdminAccountRequest r, IAdminService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateAccount(id, r, ct)).ToHttpResult(notifications));
        admin.MapPut("/users/{id:guid}/block", async (Guid id, UserBlockRequest r, IAdminService service, INotificationContext notifications, CancellationToken ct) => (await service.SetBlocked(id, r, ct)).ToHttpResult(notifications));
        admin.MapGet("/plans", async (IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.ListPlans(ct)).ToHttpResult(notifications));
        admin.MapPost("/plans", async (PlanRequest r, IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.CreatePlan(r, ct)).ToHttpResult(notifications));
        admin.MapPut("/plans/{code}", async (string code, PlanRequest r, IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdatePlan(code, r, ct)).ToHttpResult(notifications));
        admin.MapDelete("/plans/{code}", async (string code, IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.DeletePlan(code, ct)).ToHttpResult(notifications));
        admin.MapGet("/models", async (IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.ListModels(ct)).ToHttpResult(notifications));
        admin.MapPost("/models", async (AiModelRequest r, IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.CreateModel(r, ct)).ToHttpResult(notifications));
        admin.MapPut("/models/{id:guid}", async (Guid id, AiModelRequest r, IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateModel(id, r, ct)).ToHttpResult(notifications));
        admin.MapDelete("/models/{id:guid}", async (Guid id, IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.DeleteModel(id, ct)).ToHttpResult(notifications));
        admin.MapGet("/settings", async (IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.GetPlatform(ct)).ToHttpResult(notifications));
        admin.MapPut("/settings", async (PlatformSettingsRequest r, IAdminConfigService service, INotificationContext notifications, CancellationToken ct) => (await service.SavePlatform(r, ct)).ToHttpResult(notifications));
        admin.MapGet("/usage", async (DateOnly? month, IAdminService service, INotificationContext notifications, CancellationToken ct) => (await service.Usage(month, ct)).ToHttpResult(notifications));
        admin.MapPut("/businesses/{id:guid}/access", async (Guid id, BusinessAccessRequest r, IAdminService service, INotificationContext notifications, CancellationToken ct) => (await service.SetAccess(id, r, ct)).ToHttpResult(notifications));
        admin.MapPut("/businesses/{id:guid}/plan", async (Guid id, BusinessPlanRequest r, IAdminService service, INotificationContext notifications, CancellationToken ct) => (await service.SetPlan(id, r, ct)).ToHttpResult(notifications));

        app.MapGet("/api/webhooks/whatsapp", (HttpRequest request, IConfiguration configuration) =>
        {
            var expected = configuration["WhatsApp:WebhookVerifyToken"];
            return request.Query["hub.mode"] == "subscribe" && !string.IsNullOrEmpty(expected) && SameText(request.Query["hub.verify_token"].ToString(), expected)
                ? Results.Text(request.Query["hub.challenge"].ToString(), "text/plain")
                : Results.StatusCode(StatusCodes.Status403Forbidden);
        });
        app.MapPost("/api/webhooks/whatsapp", async (HttpRequest request, IConfiguration configuration, IWhatsAppService service, CancellationToken ct) =>
        {
            var secret = configuration["WhatsApp:AppSecret"];
            if (string.IsNullOrEmpty(secret)) return Results.Unauthorized();
            if (request.ContentLength > MaxWebhookBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer, ct);
            if (buffer.Length > MaxWebhookBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            var body = buffer.ToArray();
            var signature = request.Headers["X-Hub-Signature-256"].ToString();
            var expected = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body)).ToLowerInvariant();
            if (!SameText(signature, expected)) return Results.Unauthorized();
            using var document = JsonDocument.Parse(body);
            await service.AcceptWebhook(document.RootElement, ct);
            return Results.Ok();
        });
    }

    private static bool SameText(string first, string second) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(first), Encoding.UTF8.GetBytes(second));
}
