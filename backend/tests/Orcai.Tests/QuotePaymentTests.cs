using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;

namespace Orcai.Tests;

/// <summary>Customers pay approved quotes through the link; the net value goes to the business's Asaas subaccount.</summary>
public sealed class QuotePaymentTests : IDisposable
{
    private readonly ApiFactory root = new();
    private readonly WebApplicationFactory<Program> factory;
    private readonly FakeAsaas asaas = new();
    private readonly HttpClient client;

    public QuotePaymentTests()
    {
        factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Security:TokenEncryptionKey", "test-only-encryption-key-with-32-bytes-or-more");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAsaasClient>();
                services.AddSingleton<IAsaasClient>(asaas);
            });
        });
        client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Database.EnsureCreated();
    }

    public void Dispose() { client.Dispose(); factory.Dispose(); root.Dispose(); }

    private static PaymentAccountRequest Account(string document = "123.456.789-09") =>
        new("Ana Souza", "ana@example.com", document, "1990-05-10", null, "(17) 99999-0000", "Rua A", "10", null, "Centro", "14700-000", 5000m);

    private async Task<(Guid Quote, string Token)> ApprovedQuote(decimal price)
    {
        var customer = (await (await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Maria", null, null, null, null, null, null))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var quote = (await (await client.PostAsJsonAsync("/api/quotes", new QuoteRequest(customer, BusinessDate.Today.AddDays(10), 0, null, [new QuoteItemRequest(null, "Instalação", 1, price, 0)]))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/quotes/{quote}/send", null)).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var token = await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Quotes.IgnoreQueryFilters().Where(x => x.Id == quote).Select(x => x.PublicToken).SingleAsync();
        (await client.PostAsync($"/api/public/quotes/{token}/approve", null)).EnsureSuccessStatusCode();
        return (quote, token!);
    }

    private async Task<HttpResponseMessage> Webhook(string id, string payment)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/asaas") { Content = JsonContent.Create(new { id, @event = "PAYMENT_RECEIVED", payment = new { id = payment } }) };
        request.Headers.Add("asaas-access-token", FakeAsaas.Token);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task ApprovedQuoteIsPaidThroughTheBusinessSubaccount()
    {
        await CatalogTests.Register(client, "recebe");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/payments/account", Account("123"))).StatusCode);

        // The subaccount is created once; its key is stored encrypted and approval is read from Asaas.
        var created = await client.PostAsJsonAsync("/api/payments/account", Account());
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var pending = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("account");
        Assert.Equal("Pending", pending.GetProperty("status").GetString());
        Assert.Equal("https://sandbox.asaas.com/onboarding/documents", pending.GetProperty("documentLinks")[0].GetString());
        Assert.Equal("12345678909", asaas.Subaccounts.Single().CpfCnpj.Replace(".", "").Replace("-", ""));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/payments/account", Account())).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().PaymentAccounts.IgnoreQueryFilters().SingleAsync();
            Assert.DoesNotContain("subaccount-key", stored.ApiKey);
        }

        var (quote, token) = await ApprovedQuote(350m);
        // Not approved by Asaas yet: the customer cannot pay.
        Assert.False((await client.GetFromJsonAsync<JsonElement>($"/api/public/quotes/{token}")).GetProperty("canPay").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/public/quotes/{token}/pay", null)).StatusCode);

        asaas.SubaccountGeneral = "APPROVED";
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().PaymentAccounts.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.CheckedAt, (DateTime?)null));
        Assert.Equal("Approved", (await client.GetFromJsonAsync<JsonElement>("/api/payments/account")).GetProperty("account").GetProperty("status").GetString());
        Assert.True((await client.GetFromJsonAsync<JsonElement>($"/api/public/quotes/{token}")).GetProperty("canPay").GetBoolean());

        var pay = await client.PostAsync($"/api/public/quotes/{token}/pay", null);
        Assert.Equal(HttpStatusCode.OK, pay.StatusCode);
        var url = (await pay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString();
        // Asking again within the hour reuses the same checkout.
        Assert.Equal(url, (await (await client.PostAsync($"/api/public/quotes/{token}/pay", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString());
        var checkout = Assert.Single(asaas.QuoteCheckouts);
        Assert.Equal((350m, "wallet_1", 100m), (checkout.Amount, checkout.WalletId, checkout.BusinessSharePercent));
        Assert.EndsWith("/q/" + token, checkout.ReturnUrl);

        var session = url!.Split("id=")[1];
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // A payment with another value does not settle the charge.
        asaas.Payments["pay_q0"] = new AsaasPayment("pay_q0", session, "cus_q", null, QuotePayments.Reference(checkout.ChargeId), "PIX", "RECEIVED", 1m, today, today, false);
        Assert.NotEqual(HttpStatusCode.OK, (await Webhook("evt_q0", "pay_q0")).StatusCode);

        asaas.Payments["pay_q1"] = new AsaasPayment("pay_q1", session, "cus_q", null, QuotePayments.Reference(checkout.ChargeId), "PIX", "RECEIVED", 350m, today, today, false);
        Assert.Equal(HttpStatusCode.OK, (await Webhook("evt_q1", "pay_q1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Webhook("evt_q1", "pay_q1")).StatusCode);

        var charge = (await client.GetFromJsonAsync<JsonElement>("/api/charges")).EnumerateArray().Single();
        Assert.Equal("Paid", charge.GetProperty("status").GetString());
        Assert.Equal("Pix", charge.GetProperty("paymentMethod").GetString());
        var view = await client.GetFromJsonAsync<JsonElement>($"/api/public/quotes/{token}");
        Assert.True(view.GetProperty("paid").GetBoolean());
        Assert.False(view.GetProperty("canPay").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/public/quotes/{token}/pay", null)).StatusCode);

        // Refunded in Asaas: the charge is open again.
        asaas.Payments["pay_q1"] = asaas.Payments["pay_q1"] with { Status = "REFUNDED" };
        Assert.Equal(HttpStatusCode.OK, (await Webhook("evt_q2", "pay_q1")).StatusCode);
        Assert.Equal("Pending", (await client.GetFromJsonAsync<JsonElement>("/api/charges")).EnumerateArray().Single().GetProperty("status").GetString());
    }

    [Fact]
    public async Task OnlinePaymentStaysOffUntilEnabled()
    {
        asaas.QuotePaymentsEnabled = false;
        await CatalogTests.Register(client, "desligado");
        Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/payments/account")).GetProperty("available").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/payments/account", Account())).StatusCode);
        var (_, token) = await ApprovedQuote(100m);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/public/quotes/{token}/pay", null)).StatusCode);
        Assert.Empty(asaas.Subaccounts);
    }
}
