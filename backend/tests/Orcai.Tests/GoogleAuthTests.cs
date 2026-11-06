using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Orcai.Application;
using Orcai.Infrastructure;

namespace Orcai.Tests;

public sealed class GoogleAuthTests
{
    private const string Maria = "maria-token";
    private const string OtherMaria = "other-maria-token";

    private sealed class FakeGoogle : IGoogleTokenValidator
    {
        public Task<GoogleIdentity?> Validate(string credential, CancellationToken ct) => Task.FromResult(credential switch
        {
            Maria => new GoogleIdentity("sub-maria", "maria@example.com", "Maria"),
            OtherMaria => new GoogleIdentity("sub-other", "maria@example.com", "Maria"),
            _ => (GoogleIdentity?)null
        });
    }

    private static HttpClient Client(ApiFactory root)
    {
        root.CreateReadyClient().Dispose();
        return root.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IGoogleTokenValidator>();
            services.AddSingleton<IGoogleTokenValidator, FakeGoogle>();
        })).CreateClient();
    }
    private static Task<HttpResponseMessage> SignIn(HttpClient client, string credential) =>
        client.PostAsJsonAsync("/api/auth/google/signin", new GoogleSignInRequest(credential));
    private static Task<HttpResponseMessage> SignUp(HttpClient client, string credential, string business) =>
        client.PostAsJsonAsync("/api/auth/google/signup", new GoogleSignUpRequest(credential, business));

    [Fact]
    public async Task SignInDoesNotCreateAccounts()
    {
        using var root = new ApiFactory(); using var client = Client(root);
        Assert.Equal(HttpStatusCode.NotFound, (await SignIn(client, Maria)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SignIn(client, Maria)).StatusCode);
    }

    [Fact]
    public async Task InvalidTokenIsRejectedOnBothRoutes()
    {
        using var root = new ApiFactory(); using var client = Client(root);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(client, "forged")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignUp(client, "forged", "Studio")).StatusCode);
    }

    [Fact]
    public async Task SignUpCreatesBusinessAndThenSignInWorks()
    {
        using var root = new ApiFactory(); using var client = Client(root);
        Assert.Equal(HttpStatusCode.BadRequest, (await SignUp(client, Maria, "  ")).StatusCode);

        var created = await SignUp(client, Maria, "Studio Maria");
        created.EnsureSuccessStatusCode();
        Assert.Contains(created.Headers.GetValues("Set-Cookie"), x => x.Contains("HttpOnly", StringComparison.OrdinalIgnoreCase));
        var auth = (await created.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.Equal("Maria", auth.Name);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        Assert.Equal("Studio Maria", (await client.GetFromJsonAsync<BusinessResponse>("/api/business"))!.Name);
        client.DefaultRequestHeaders.Authorization = null;

        (await SignIn(client, Maria)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task SignUpWithExistingAccountDoesNotCreateSecondBusiness()
    {
        using var root = new ApiFactory(); using var client = Client(root);
        (await SignUp(client, Maria, "Studio Maria")).EnsureSuccessStatusCode();
        var again = await SignUp(client, Maria, "Outra Empresa");
        again.EnsureSuccessStatusCode();
        var auth = (await again.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        Assert.Equal("Studio Maria", (await client.GetFromJsonAsync<BusinessResponse>("/api/business"))!.Name);
    }

    [Fact]
    public async Task SignInLinksPasswordAccountWithSameEmailAndKeepsPassword()
    {
        using var root = new ApiFactory(); using var client = Client(root);
        (await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Maria", "MARIA@example.com", "uma-senha-segura-2026", "Studio Maria"))).EnsureSuccessStatusCode();
        (await SignIn(client, Maria)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("maria@example.com", "uma-senha-segura-2026"))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task AccountLinkedToOneGoogleIdentityRejectsAnother()
    {
        using var root = new ApiFactory(); using var client = Client(root);
        (await SignUp(client, Maria, "Studio Maria")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await SignIn(client, OtherMaria)).StatusCode);
    }

    [Fact]
    public async Task BlockedAccountCannotSignInWithGoogleOrRefresh()
    {
        using var root = new ApiFactory(); using var client = Client(root);
        (await SignUp(client, Maria, "Studio Maria")).EnsureSuccessStatusCode();
        using (var scope = root.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(x => x.BlockedAt, DateTime.UtcNow));
        }
        Assert.Equal(HttpStatusCode.Conflict, (await SignIn(client, Maria)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SignUp(client, Maria, "Outra")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task MissingClientIdReportsNotConfigured()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        var response = await SignIn(client, "any-token");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("não está configurado", await response.Content.ReadAsStringAsync());
    }
}
