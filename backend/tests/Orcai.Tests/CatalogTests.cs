using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Tests;

public sealed class CatalogTests
{
    internal static async Task<AuthResponse> Register(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Teste", name + "@example.com", "senha-segura-123456", name));
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth;
    }
    internal static async Task Login(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(name + "@example.com", "senha-segura-123456"));
        response.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await response.Content.ReadFromJsonAsync<AuthResponse>())!.AccessToken);
    }
    [Fact]
    public async Task OtherBusinessCannotReadUpdateOrDeleteCatalog()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await Register(client, "a");
        var customerResponse = await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Cliente A", null, null, null, null, null, null));
        customerResponse.EnsureSuccessStatusCode();
        var customer = (await customerResponse.Content.ReadFromJsonAsync<Customer>())!;
        var productResponse = await client.PostAsJsonAsync("/api/products", new ProductRequest("Serviço A", null, "un", 100));
        productResponse.EnsureSuccessStatusCode();
        var product = (await productResponse.Content.ReadFromJsonAsync<ProductService>())!;
        await Register(client, "b");
        Assert.Empty((await client.GetFromJsonAsync<Customer[]>("/api/customers"))!);
        Assert.Empty((await client.GetFromJsonAsync<ProductService[]>("/api/products"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/customers/" + customer.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/customers/" + customer.Id, new CustomerRequest("Hack", null, null, null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/customers/" + customer.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/products/" + product.Id, new ProductRequest("Hack", null, "un", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/products/" + product.Id)).StatusCode);
    }
    [Fact]
    public async Task NegativePricesAndBlankCustomersAreRejected()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await Register(client, "validations");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/products", new ProductRequest("Serviço", null, "un", -1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/products", new ProductRequest("Serviço", null, "un", 1.001m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/customers", new CustomerRequest(" ", null, null, null, null, null, null))).StatusCode);
    }
    [Fact]
    public async Task CustomersArePagedSearchableByContactAndScopedToTheBusiness()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await Register(client, "paged");
        for (var i = 1; i <= 12; i++)
            (await client.PostAsJsonAsync("/api/customers", new CustomerRequest($"Cliente {i:00}", null, $"cliente{i}@example.com", i == 7 ? "(17) 3322-4665" : null, null, null, null))).EnsureSuccessStatusCode();
        var second = await client.GetFromJsonAsync<JsonElement>("/api/customers/page?page=2&pageSize=10");
        Assert.Equal(12, second.GetProperty("total").GetInt32());
        Assert.Equal(["Cliente 11", "Cliente 12"], second.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        var byPhone = await client.GetFromJsonAsync<JsonElement>("/api/customers/page?search=3322");
        Assert.Equal("Cliente 07", Assert.Single(byPhone.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        var byEmail = await client.GetFromJsonAsync<JsonElement>("/api/customers/page?search=CLIENTE12@");
        Assert.Equal(1, byEmail.GetProperty("total").GetInt32());
        Assert.Equal(100, (await client.GetFromJsonAsync<JsonElement>("/api/customers/page?pageSize=500")).GetProperty("pageSize").GetInt32());
        await Register(client, "paged-other");
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/customers/page")).GetProperty("total").GetInt32());
    }
}
