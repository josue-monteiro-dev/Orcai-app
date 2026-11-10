using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Orcai.Application;
using Orcai.Infrastructure;
using Orcai.Infrastructure.Services;

namespace Orcai.Tests;

public sealed class AuthSecurityTests
{
    private const string Password = "uma-senha-segura-2026";
    private const string Email = "dona@example.com";

    private sealed class FakeEmail : IEmailSender
    {
        public BlockingCollection<string> Bodies { get; } = [];
        public Task Send(string recipient, string subject, string body, CancellationToken ct)
        {
            Bodies.Add(body, ct);
            return Task.CompletedTask;
        }
    }

    private sealed class Harness : IDisposable
    {
        private readonly ApiFactory root = new();
        public FakeEmail Mail { get; } = new();
        public HttpClient Client { get; }
        public Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory { get; }

        public Harness()
        {
            root.CreateReadyClient().Dispose();
            Factory = root.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Security:TokenEncryptionKey", "test-only-encryption-key-with-32-bytes-or-more");
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IEmailSender>();
                    services.AddSingleton<IEmailSender>(Mail);
                });
            });
            Client = Factory.CreateClient();
        }

        public async Task<AuthResponse> Register()
        {
            var response = await Client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Dona", Email, Password, "Studio"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
            return auth;
        }

        public Task<HttpResponseMessage> Login(string password = Password, string? code = null) =>
            Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, password, code));

        public void Dispose() { Client.Dispose(); Factory.Dispose(); root.Dispose(); }
    }

    private static string CurrentCode(string secret, int offset = 0) => Totp.Code(secret, Totp.CurrentStep(DateTime.UtcNow) + offset);

    private static async Task<(string Secret, string[] Recovery)> EnableMfa(Harness harness)
    {
        var setup = (await (await harness.Client.PostAsync("/api/auth/mfa/setup", null)).Content.ReadFromJsonAsync<MfaSetupResponse>())!;
        var enabled = await harness.Client.PostAsJsonAsync("/api/auth/mfa/enable", new MfaCodeRequest(CurrentCode(setup.Secret)));
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        return (setup.Secret, (await enabled.Content.ReadFromJsonAsync<MfaRecoveryCodesResponse>())!.Codes);
    }

    [Fact]
    public void TotpMatchesTheRfc6238Vector()
    {
        // RFC 6238 appendix B, SHA-1, T = 59 s, secret "12345678901234567890", truncated to 6 digits.
        var secret = Totp.Base32("12345678901234567890"u8);
        // Public test vector from the RFC, not a credential: it only encodes the digits above.
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", secret); // ggignore
        Assert.Equal("287082", Totp.Code(secret, 1));
    }

    [Fact]
    public async Task ForgotPasswordAnswersTheSameWithOrWithoutAnAccount()
    {
        using var harness = new Harness();
        await harness.Register();
        var known = await harness.Client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(Email));
        var unknown = await harness.Client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest("ninguem@example.com"));
        Assert.Equal(HttpStatusCode.NoContent, known.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, unknown.StatusCode);
        Assert.True(harness.Mail.Bodies.TryTake(out _, TimeSpan.FromSeconds(5)));
        Assert.False(harness.Mail.Bodies.TryTake(out _, TimeSpan.FromMilliseconds(200)));
    }

    [Fact]
    public async Task ResetChangesThePasswordOnceAndEndsOpenSessions()
    {
        using var harness = new Harness();
        await harness.Register();
        await harness.Client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(Email));
        Assert.True(harness.Mail.Bodies.TryTake(out var body, TimeSpan.FromSeconds(5)));
        var token = Regex.Match(body!, "token=([0-9a-f]+)").Groups[1].Value;
        const string newPassword = "outra-senha-segura-2026";

        Assert.Equal(HttpStatusCode.BadRequest, (await harness.Client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, "curta"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await harness.Client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, newPassword))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await harness.Client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, "mais-uma-senha-2026"))).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await harness.Login()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await harness.Login(newPassword)).StatusCode);

        using var scope = harness.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        Assert.Equal(1, await db.RefreshTokens.CountAsync(x => x.RevokedAt == null));
    }

    [Fact]
    public async Task ANewResetLinkCancelsThePreviousOne()
    {
        using var harness = new Harness();
        await harness.Register();
        await harness.Client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(Email));
        Assert.True(harness.Mail.Bodies.TryTake(out var first, TimeSpan.FromSeconds(5)));
        await harness.Client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(Email));
        Assert.True(harness.Mail.Bodies.TryTake(out _, TimeSpan.FromSeconds(5)));
        var token = Regex.Match(first!, "token=([0-9a-f]+)").Groups[1].Value;
        Assert.Equal(HttpStatusCode.BadRequest, (await harness.Client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, "outra-senha-segura-2026"))).StatusCode);
    }

    [Fact]
    public async Task LoginAsksForTheCodeOnlyAfterMfaIsEnabled()
    {
        using var harness = new Harness();
        await harness.Register();
        Assert.Equal(HttpStatusCode.OK, (await harness.Login()).StatusCode);
        var (secret, _) = await EnableMfa(harness);

        var missing = await harness.Login();
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("totpCode", await missing.Content.ReadAsStringAsync());
        Assert.NotEqual(HttpStatusCode.OK, (await harness.Login(code: "abcdef")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await harness.Login("senha-errada-2026-abc", CurrentCode(secret, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await harness.Login(code: CurrentCode(secret, 1))).StatusCode);
    }

    [Fact]
    public async Task ACodeCannotBeUsedTwice()
    {
        using var harness = new Harness();
        await harness.Register();
        var (secret, _) = await EnableMfa(harness);
        var code = CurrentCode(secret, 1);
        Assert.Equal(HttpStatusCode.OK, (await harness.Login(code: code)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await harness.Login(code: code)).StatusCode);
    }

    [Fact]
    public async Task RecoveryCodeWorksOnce()
    {
        using var harness = new Harness();
        await harness.Register();
        var (_, recovery) = await EnableMfa(harness);
        Assert.Equal(8, recovery.Length);
        Assert.Equal(HttpStatusCode.OK, (await harness.Login(code: recovery[0])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await harness.Login(code: recovery[0])).StatusCode);
    }

    [Fact]
    public async Task DisablingRequiresAValidCode()
    {
        using var harness = new Harness();
        await harness.Register();
        var (secret, _) = await EnableMfa(harness);
        Assert.Equal(HttpStatusCode.BadRequest, (await harness.Client.PostAsJsonAsync("/api/auth/mfa/disable", new MfaCodeRequest("abc"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await harness.Client.PostAsJsonAsync("/api/auth/mfa/disable", new MfaCodeRequest(CurrentCode(secret, 1)))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await harness.Login()).StatusCode);
    }

    [Fact]
    public async Task MfaEndpointsRequireASession()
    {
        using var harness = new Harness();
        await harness.Register();
        harness.Client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await harness.Client.PostAsync("/api/auth/mfa/setup", null)).StatusCode);
    }

    [Fact]
    public async Task LegalPagesArePublicButOnlyAdminsPublish()
    {
        using var harness = new Harness();
        var empty = (await harness.Client.GetFromJsonAsync<LegalDocumentResponse>("/api/public/legal/privacy"))!;
        Assert.Equal("", empty.Text);
        Assert.Equal(HttpStatusCode.NotFound, (await harness.Client.GetAsync("/api/public/legal/other")).StatusCode);
        await harness.Register();
        Assert.Equal(HttpStatusCode.Forbidden, (await harness.Client.PutAsJsonAsync("/api/admin/legal/privacy", new LegalDocumentRequest("texto"))).StatusCode);
    }
}
