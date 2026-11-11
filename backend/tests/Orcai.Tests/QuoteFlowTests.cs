using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;
namespace Orcai.Tests;

public sealed class QuoteFlowTests
{
    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode) throw new Exception(response.StatusCode + ": " + await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static async Task<(Guid customer, Guid product)> Catalog(HttpClient client)
    {
        var c = await Json(await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Cliente", "123", "private@example.com", null, null, null, "NOTA INTERNA")));
        var p = await Json(await client.PostAsJsonAsync("/api/products", new ProductRequest("Serviço", null, "un", 100)));
        return (c.GetProperty("id").GetGuid(), p.GetProperty("id").GetGuid());
    }
    private static QuoteRequest Request(Guid customer, Guid? product = null) => new(customer, BusinessDate.Today.AddDays(7), 5, "Entrega em sete dias", [new(product, "Serviço original", 2, 100, 10)]);
    [Fact]
    public async Task FullWorkflowPreservesSnapshotsAndRegistersPayment()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        var auth = await CatalogTests.Register(client, "flow"); var ids = await Catalog(client);
        var q = await Json(await client.PostAsJsonAsync("/api/quotes", Request(ids.customer, ids.product)));
        var id = q.GetProperty("id").GetGuid(); var token = q.GetProperty("publicToken").GetString();
        Assert.Equal(185, q.GetProperty("total").GetDecimal()); Assert.Equal("ORC-000001", q.GetProperty("number").GetString());
        await Json(await client.PutAsJsonAsync("/api/products/" + ids.product, new ProductRequest("Novo serviço", null, "un", 999)));
        var original = await Json(await client.GetAsync("/api/quotes/" + id)); Assert.Equal(100, original.GetProperty("items")[0].GetProperty("unitPrice").GetDecimal());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/charges", new ChargeRequest(id, BusinessDate.Today.AddDays(7)))).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/public/quotes/" + token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/public/quotes/" + token + "/approve", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        await Json(await client.PostAsync("/api/quotes/" + id + "/send", null));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync("/api/quotes/" + id, Request(ids.customer))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync("/api/quotes/" + id)).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        var view = await Json(await client.GetAsync("/api/public/quotes/" + token));
        Assert.Equal("Viewed", view.GetProperty("status").GetString());
        Assert.False(view.TryGetProperty("id", out _)); Assert.DoesNotContain("private@example.com", view.ToString()); Assert.DoesNotContain("NOTA INTERNA", view.ToString());
        var approved = await Json(await client.PostAsync("/api/public/quotes/" + token + "/approve", null));
        Assert.Equal("Approved", approved.GetProperty("status").GetString()); Assert.NotEqual(JsonValueKind.Null, approved.GetProperty("respondedAt").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/public/quotes/" + token + "/reject", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var charge = await Json(await client.PostAsJsonAsync("/api/charges", new ChargeRequest(id, BusinessDate.Today.AddDays(7))));
        var chargeId = charge.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/charges", new ChargeRequest(id, BusinessDate.Today.AddDays(7)))).StatusCode);
        var paid = await Json(await client.PostAsJsonAsync("/api/charges/" + chargeId + "/mark-paid", new { paymentMethod = "Pix" }));
        Assert.Equal("Paid", paid.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/charges/" + chargeId + "/mark-paid", new { paymentMethod = "Cash" })).StatusCode);
        var summary = await Json(await client.GetAsync("/api/dashboard/summary"));
        Assert.Equal(185, summary.GetProperty("receivedAmount").GetDecimal()); Assert.Equal(100, summary.GetProperty("approvalRate").GetDecimal());
        Assert.Equal(1, summary.GetProperty("customers").GetInt32()); Assert.Equal(1, summary.GetProperty("newCustomers").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync("/api/customers/" + ids.customer)).StatusCode);
        var archived = await Json(await client.DeleteAsync("/api/products/" + ids.product)); Assert.True(archived.GetProperty("archived").GetBoolean());
        var pdf = await client.GetAsync("/api/quotes/" + id + "/pdf"); pdf.EnsureSuccessStatusCode(); Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var bytes = await pdf.Content.ReadAsByteArrayAsync(); Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }
    [Fact]
    public async Task DraftEditDuplicateAndTenantIsolation()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        var auth = await CatalogTests.Register(client, "owner"); var ids = await Catalog(client);
        var q = await Json(await client.PostAsJsonAsync("/api/quotes", Request(ids.customer, ids.product))); var id = q.GetProperty("id").GetGuid();
        var updated = await Json(await client.PutAsJsonAsync("/api/quotes/" + id, Request(ids.customer) with { Discount = 15 }));
        Assert.Equal(175, updated.GetProperty("total").GetDecimal()); Assert.Equal(1, updated.GetProperty("items").GetArrayLength());
        var copy = await Json(await client.PostAsync("/api/quotes/" + id + "/duplicate", null)); Assert.Equal("ORC-000002", copy.GetProperty("number").GetString()); Assert.NotEqual(q.GetProperty("publicToken").GetString(), copy.GetProperty("publicToken").GetString());
        await CatalogTests.Register(client, "intruder");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/quotes/" + id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/quotes/" + id + "/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/quotes/" + id + "/send", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/quotes/" + id + "/duplicate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/quotes/" + id)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/quotes", Request(ids.customer, ids.product))).StatusCode);
        var other = await Catalog(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/quotes", Request(other.customer, ids.product))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/charges", new ChargeRequest(id, BusinessDate.Today))).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/quotes/" + copy.GetProperty("id").GetGuid())).StatusCode);
    }
    [Fact]
    public async Task ExpiredQuotesCannotBeApprovedOrResent()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "expiry"); var ids = await Catalog(client);
        var q = await Json(await client.PostAsJsonAsync("/api/quotes", Request(ids.customer))); var id = q.GetProperty("id").GetGuid(); var token = q.GetProperty("publicToken").GetString();
        await Json(await client.PostAsync("/api/quotes/" + id + "/send", null));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
            var entity = await db.Quotes.IgnoreQueryFilters().SingleAsync(x => x.Id == id);
            scope.ServiceProvider.GetRequiredService<CurrentTenant>().BusinessId = entity.BusinessId;
            entity.ExpirationDate = BusinessDate.Today.AddDays(-1); await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/quotes/" + id + "/send", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal("Expired", (await Json(await client.GetAsync("/api/public/quotes/" + token))).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/public/quotes/" + token + "/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/public/quotes/not-a-token")).StatusCode);
    }
    [Fact]
    public void CalculationsRoundAndRejectExcessiveDiscounts()
    {
        var q = new Quote { Discount = 1, Items = [new QuoteItem { Quantity = .3333m, UnitPrice = 10, Discount = .33m }] };
        QuoteRules.Calculate(q); Assert.Equal(3.33m, q.Subtotal); Assert.Equal(2m, q.Total);
        q.Discount = 100; Assert.Throws<BusinessRuleException>(() => QuoteRules.Calculate(q));
        q.Discount = 0; q.Items[0].Discount = 99; Assert.Throws<BusinessRuleException>(() => QuoteRules.Calculate(q));
        q.Items[0].Discount = 0; q.Items[0].Quantity = 0; Assert.Throws<BusinessRuleException>(() => QuoteRules.Calculate(q));
    }
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("192.168.1.1")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("fc00::1")]
    public void LogosCannotConnectToPrivateNetworks(string address) => Assert.False(SafeLogo.IsPublic(IPAddress.Parse(address)));
    [Theory]
    [InlineData("1.0075", "10", "10.08")]
    [InlineData("2.675", "1", "2.68")]
    public void MonetaryMidpointsRoundAwayFromZero(string quantity, string price, string expected)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var q = new Quote { Items = [new QuoteItem { Quantity = decimal.Parse(quantity, culture), UnitPrice = decimal.Parse(price, culture) }] };
        QuoteRules.Calculate(q);
        Assert.Equal(decimal.Parse(expected, culture), q.Total);
    }
    [Fact]
    public void ImageDimensionsAreCheckedBeforeDecoding()
    {
        byte[] png = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82, 0, 0, 0, 100, 0, 0, 0, 100];
        Assert.True(SafeLogo.HasSafeDimensions(png));
        png[16] = 127;
        Assert.False(SafeLogo.HasSafeDimensions(png));
        Assert.False(SafeLogo.HasSafeDimensions([1, 2, 3]));
    }
}
