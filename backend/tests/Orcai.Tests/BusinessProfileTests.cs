using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Orcai.Infrastructure;

namespace Orcai.Tests;

public sealed class BusinessProfileTests : IDisposable
{
    // 1×1 PNG.
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private readonly ApiFactory factory = new();
    private readonly HttpClient client;

    public BusinessProfileTests()
    {
        client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Database.EnsureCreated();
    }

    public void Dispose() { client.Dispose(); factory.Dispose(); }

    private Task<HttpResponseMessage> Upload(byte[] data, string name = "logo.png", string type = "image/png")
    {
        var file = new ByteArrayContent(data);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        return client.PutAsync("/api/business/logo", new MultipartFormDataContent { { file, "file", name } });
    }

    [Fact]
    public async Task OnboardingGuideOpensOnceForTheAccount()
    {
        await CatalogTests.Register(client, "guia");
        Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/business/onboarding-guide")).GetProperty("hasSeen").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync("/api/business/onboarding-guide", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync("/api/business/onboarding-guide", null)).StatusCode);
        Assert.True((await client.GetFromJsonAsync<JsonElement>("/api/business/onboarding-guide")).GetProperty("hasSeen").GetBoolean());
    }

    [Fact]
    public async Task UploadedLogoIsServedPubliclyAndCanBeRemoved()
    {
        await CatalogTests.Register(client, "logo");
        var response = await Upload(Png);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var url = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("logoUrl").GetString()!;
        Assert.StartsWith("/api/public/logos/", url);
        Assert.Equal(url, (await client.GetFromJsonAsync<JsonElement>("/api/business")).GetProperty("logoUrl").GetString());

        using var anonymous = factory.CreateClient();
        var image = await anonymous.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await image.Content.ReadAsByteArrayAsync());

        // Saving the profile without an address keeps the uploaded logo.
        var profile = await client.PutAsJsonAsync("/api/business", new { name = "logo", document = (string?)null, email = (string?)null, phone = (string?)null, whatsApp = (string?)null, address = (string?)null });
        Assert.Equal(url, (await profile.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("logoUrl").GetString());

        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync("/api/business/logo")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>("/api/business")).GetProperty("logoUrl").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task OnlyRealPngOrJpegUpToOneMegabyteIsAccepted()
    {
        await CatalogTests.Register(client, "logo-invalido");
        // The browser's name and type do not matter: the content decides.
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload("<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray(), "logo.png")).StatusCode);
        var tooLarge = new byte[1024 * 1024 + 1];
        Png.CopyTo(tooLarge, 0);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(tooLarge)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Upload(Png, "logo.jpg", "image/jpeg")).StatusCode);
    }

    [Fact]
    public async Task LogoUploadNeedsSignIn()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Upload(Png)).StatusCode);
    }
}
