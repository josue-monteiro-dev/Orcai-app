using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Orcai.Api;
using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Domain;

namespace Orcai.Tests;

/// <summary>Checks the wire format of the provider clients without calling the providers.</summary>
public sealed class IntegrationClientTests
{
    private sealed class Handler(HttpStatusCode status, string response) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(x => new KeyValuePair<string, string?>(x.Key, x.Value))).Build();

    private static readonly (string, string)[] OpenAi = [("OpenAI:ApiKey", "sk-teste")];

    private sealed class StubConfig(string graphVersion) : IConfigProvider
    {
        public Task<PlatformSettings> Platform(CancellationToken ct) => Task.FromResult(new PlatformSettings { WhatsAppGraphApiVersion = graphVersion });
        public Task<BusinessSettings> Business(CancellationToken ct) => throw new NotSupportedException();
        public Task<Plan> CurrentPlan(CancellationToken ct) => throw new NotSupportedException();
        public Task<AiModel?> Model(Plan plan, AiFeature feature, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public async Task OpenAiSendsResponsesRequestAndReadsTextAndCost()
    {
        var handler = new Handler(HttpStatusCode.OK, """
            {"output":[{"type":"reasoning","summary":[]},{"type":"message","content":[{"type":"output_text","text":"Olá"},{"type":"output_text","text":" Ana"}]}],
             "usage":{"input_tokens":1000,"input_tokens_details":{"cached_tokens":400},"output_tokens":100}}
            """);
        var client = new OpenAiClient(new HttpClient(handler), Config(OpenAi));

        var result = await client.Complete(new AiRequest("modelo-mensagem", "Regras", [new AiMessage("user", "Oi")]), default);

        Assert.Equal("https://api.openai.com/v1/responses", handler.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Request.Headers.Authorization!.Scheme);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("modelo-mensagem", body.RootElement.GetProperty("model").GetString());
        Assert.False(body.RootElement.GetProperty("store").GetBoolean());
        Assert.Equal("Regras", body.RootElement.GetProperty("instructions").GetString());
        Assert.False(body.RootElement.TryGetProperty("tools", out _));
        Assert.Equal("Olá Ana", result.Text);
        Assert.Null(result.ToolCall);
        Assert.Equal(400, result.Usage.CachedInputTokens);
    }

    [Fact]
    public async Task OpenAiSendsToolsAndReadsFunctionCall()
    {
        var handler = new Handler(HttpStatusCode.OK, """
            {"output":[{"type":"function_call","name":"create_quote","arguments":"{\"items\":[]}","call_id":"c1"}],"usage":{"input_tokens":1,"output_tokens":1}}
            """);
        var client = new OpenAiClient(new HttpClient(handler), Config(OpenAi));

        var result = await client.Complete(new AiRequest("modelo-agente", "R", [new AiMessage("user", "Oi")], [new AiTool("create_quote", "d", new { type = "object" })]), default);

        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("modelo-agente", body.RootElement.GetProperty("model").GetString());
        var tool = body.RootElement.GetProperty("tools")[0];
        Assert.Equal("function", tool.GetProperty("type").GetString());
        Assert.Equal("create_quote", tool.GetProperty("name").GetString());
        Assert.True(tool.GetProperty("strict").GetBoolean());
        Assert.Equal("create_quote", result.ToolCall!.Name);
        Assert.Equal("""{"items":[]}""", result.ToolCall.Arguments);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.OK, "não é json")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task OpenAiFailuresBecomeUnavailable(HttpStatusCode status, string response)
    {
        var client = new OpenAiClient(new HttpClient(new Handler(status, response)), Config(OpenAi));
        await Assert.ThrowsAsync<AiUnavailableException>(() => client.Complete(new AiRequest("m", "R", []), default));
    }

    [Fact]
    public void OpenAiNeedsAKey() => Assert.False(new OpenAiClient(new HttpClient(), Config()).IsConfigured);

    [Fact]
    public async Task MetaSendsTextAndReturnsMessageId()
    {
        var handler = new Handler(HttpStatusCode.OK, """{"messages":[{"id":"wamid.1"}]}""");
        var client = new MetaWhatsAppClient(new HttpClient(handler), new StubConfig("v99.0"));

        var id = await client.SendText("1000", "token", "5511999998888", "Olá", default);

        Assert.Equal("wamid.1", id);
        Assert.Equal("https://graph.facebook.com/v99.0/1000/messages", handler.Request!.RequestUri!.ToString());
        Assert.Equal("token", handler.Request.Headers.Authorization!.Parameter);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("whatsapp", body.RootElement.GetProperty("messaging_product").GetString());
        Assert.Equal("5511999998888", body.RootElement.GetProperty("to").GetString());
        Assert.Equal("Olá", body.RootElement.GetProperty("text").GetProperty("body").GetString());
    }

    [Fact]
    public async Task MetaReportsClosedWindowAndOtherErrors()
    {
        var closed = new MetaWhatsAppClient(new HttpClient(new Handler(HttpStatusCode.BadRequest, """{"error":{"code":131047}}""")), new StubConfig("v1"));
        Assert.True((await Assert.ThrowsAsync<WhatsAppSendException>(() => closed.SendText("1", "t", "2", "x", default))).WindowClosed);
        var other = new MetaWhatsAppClient(new HttpClient(new Handler(HttpStatusCode.Unauthorized, """{"error":{"code":190}}""")), new StubConfig("v1"));
        Assert.False((await Assert.ThrowsAsync<WhatsAppSendException>(() => other.Verify("1", "t", default))).WindowClosed);
    }

    [Fact]
    public void TokenProtectorRoundTripsAndDetectsTampering()
    {
        var protector = new AesTokenProtector(Config(("Security:TokenEncryptionKey", new string('k', 32))));
        var stored = protector.Protect("segredo");
        Assert.NotEqual(stored, protector.Protect("segredo")); // Random nonce.
        Assert.DoesNotContain("segredo", stored);
        Assert.Equal("segredo", protector.Unprotect(stored));

        var other = new AesTokenProtector(Config(("Security:TokenEncryptionKey", new string('x', 32))));
        Assert.ThrowsAny<Exception>(() => { other.Unprotect(stored); });
        Assert.False(new AesTokenProtector(Config(("Security:TokenEncryptionKey", "curta"))).IsConfigured);
    }

    [Fact]
    public void CostComesFromTheModelPricesAndCachedFallsBackToInput()
    {
        var model = new AiModel { InputPricePerMillionUsd = 2, CachedInputPricePerMillionUsd = 1, OutputPricePerMillionUsd = 10 };
        Assert.Equal(0.0026m, model.EstimateCost(1000, 400, 100)); // (600 x 2 + 400 x 1 + 100 x 10) / 1,000,000
        Assert.Equal(0.003m, new AiModel { InputPricePerMillionUsd = 2, OutputPricePerMillionUsd = 10 }.EstimateCost(1000, 400, 100));
        Assert.Equal(0m, new AiModel().EstimateCost(1000, 0, 100));
    }

    [Fact]
    public async Task MetaRefusesToSendWithoutAConfiguredVersion()
    {
        var client = new MetaWhatsAppClient(new HttpClient(new Handler(HttpStatusCode.OK, "{}")), new StubConfig(""));
        await Assert.ThrowsAsync<WhatsAppSendException>(() => client.SendText("1", "t", "2", "x", default));
    }
}
