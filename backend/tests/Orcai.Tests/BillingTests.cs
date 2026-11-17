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

/// <summary>Asaas stand-in: the tests decide what its API answers when the service reads a payment back.</summary>
public sealed class FakeAsaas : IAsaasClient
{
    public const string Token = "token-do-webhook-asaas-com-mais-de-32-caracteres";
    public List<BillingCheckout> Created { get; } = [];
    public Dictionary<string, AsaasPayment> Payments { get; } = [];
    public Dictionary<string, AsaasSubscription> Subscriptions { get; } = [];
    public List<string> Cancelled { get; } = [];
    public bool IsConfigured => true;
    public decimal ChargeAmount(decimal planPrice) => planPrice;
    public bool VerifyWebhook(string? token) => token == Token;
    public Task<AsaasCheckoutSession> CreateCheckout(BillingCheckout checkout, string planName, CancellationToken ct)
    {
        Created.Add(checkout);
        var id = Guid.NewGuid().ToString();
        return Task.FromResult(new AsaasCheckoutSession(id, "https://sandbox.asaas.com/checkoutSession/show?id=" + id));
    }
    public Task<IReadOnlyList<AsaasPayment>> CheckoutPayments(string checkoutId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AsaasPayment>>(Payments.Values.Where(x => x.CheckoutSession == checkoutId).ToList());
    public Task<IReadOnlyList<AsaasPayment>> SubscriptionPayments(string subscriptionId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AsaasPayment>>(Payments.Values.Where(x => x.Subscription == subscriptionId).ToList());
    public Task<AsaasPayment> Payment(string paymentId, CancellationToken ct) => Task.FromResult(Payments[paymentId]);
    public Task<AsaasSubscription> Subscription(string subscriptionId, CancellationToken ct) => Task.FromResult(Subscriptions[subscriptionId]);
    public Task CancelSubscription(string subscriptionId, CancellationToken ct) { Cancelled.Add(subscriptionId); return Task.CompletedTask; }
    public bool QuotePaymentsEnabled { get; set; } = true;
    public List<PaymentAccountRequest> Subaccounts { get; } = [];
    public string SubaccountGeneral { get; set; } = "PENDING";
    public List<QuoteCheckoutRequest> QuoteCheckouts { get; } = [];
    public Task<AsaasSubaccount> CreateSubaccount(PaymentAccountRequest request, CancellationToken ct)
    {
        Subaccounts.Add(request);
        return Task.FromResult(new AsaasSubaccount("acc_" + Subaccounts.Count, "wallet_" + Subaccounts.Count, "subaccount-key-" + Subaccounts.Count));
    }
    public Task<AsaasSubaccountStatus> SubaccountStatus(string subaccountApiKey, CancellationToken ct) =>
        Task.FromResult(new AsaasSubaccountStatus(SubaccountGeneral, SubaccountGeneral == "APPROVED" ? [] : ["https://sandbox.asaas.com/onboarding/documents"]));
    public Task<AsaasCheckoutSession> CreateQuoteCheckout(QuoteCheckoutRequest request, CancellationToken ct)
    {
        QuoteCheckouts.Add(request);
        var id = Guid.NewGuid().ToString();
        return Task.FromResult(new AsaasCheckoutSession(id, "https://sandbox.asaas.com/checkoutSession/show?id=" + id));
    }
    public List<string> Refunded { get; } = [];
    public Task<AsaasPayment> RefundPayment(string paymentId, CancellationToken ct)
    {
        Refunded.Add(paymentId);
        Payments[paymentId] = Payments[paymentId] with { Status = "REFUNDED" };
        return Task.FromResult(Payments[paymentId]);
    }
}

public sealed class BillingTests : IDisposable
{
    private readonly ApiFactory root = new();
    private readonly WebApplicationFactory<Program> factory;
    private readonly FakeAsaas asaas = new();
    private readonly HttpClient client;

    public BillingTests()
    {
        factory = root.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAsaasClient>();
            services.AddSingleton<IAsaasClient>(asaas);
        }));
        client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Database.EnsureCreated();
    }

    public void Dispose() { client.Dispose(); factory.Dispose(); root.Dispose(); }

    private async Task WithDb(Func<OrcaiDbContext, Task> action)
    {
        using var scope = factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<OrcaiDbContext>());
        await scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync("*");
    }

    private Task<HttpResponseMessage> CreateCustomer() =>
        client.PostAsJsonAsync("/api/customers", new CustomerRequest("Maria", null, null, null, null, null, null));

    private Task ExpireTrial(string name) => WithDb(db => db.Businesses.IgnoreQueryFilters().Where(x => x.Name == name)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.TrialEndsAt, DateTime.UtcNow.AddMinutes(-1))));

    private async Task<HttpResponseMessage> Webhook(object payload, string token = FakeAsaas.Token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/asaas") { Content = JsonContent.Create(payload) };
        request.Headers.Add("asaas-access-token", token);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task NewAccountsGetSevenDaysOnTheEssentialPlan()
    {
        await CatalogTests.Register(client, "teste-novo");
        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.Equal("essential", billing.GetProperty("planCode").GetString());
        Assert.True(billing.GetProperty("onTrial").GetBoolean());
        Assert.False(billing.GetProperty("expired").GetBoolean());
        var ends = billing.GetProperty("trialEndsAt").GetDateTime();
        Assert.InRange(ends, DateTime.UtcNow.AddDays(7).AddMinutes(-5), DateTime.UtcNow.AddDays(7).AddMinutes(5));
        Assert.Equal(HttpStatusCode.Created, (await CreateCustomer()).StatusCode);
    }

    [Fact]
    public async Task ExpiredTrialKeepsDataReadableButBlocksChanges()
    {
        await CatalogTests.Register(client, "teste-vencido");
        Assert.Equal(HttpStatusCode.Created, (await CreateCustomer()).StatusCode);
        await ExpireTrial("teste-vencido");

        Assert.Equal(HttpStatusCode.PaymentRequired, (await CreateCustomer()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/customers")).StatusCode);
        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.True(billing.GetProperty("expired").GetBoolean());
        // Paying is still possible.
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("essential", "pix"))).StatusCode);
    }

    [Fact]
    public async Task AccountsCreatedBeforeTheTrialHaveNoLimit()
    {
        await CatalogTests.Register(client, "conta-antiga");
        await WithDb(db => db.Businesses.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.TrialEndsAt, (DateTime?)null)));
        Assert.Equal(HttpStatusCode.Created, (await CreateCustomer()).StatusCode);
        Assert.True((await client.GetFromJsonAsync<JsonElement>("/api/billing")).GetProperty("unlimited").GetBoolean());
    }

    [Fact]
    public async Task ConfirmedPixPaymentReleasesAMonthOnTheChosenPlan()
    {
        await CatalogTests.Register(client, "pagante-pix");
        await ExpireTrial("pagante-pix");
        var start = await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("agent", "pix"));
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.StartsWith("https://sandbox.asaas.com/", (await start.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString());
        string session = "";
        await WithDb(async db => session = (await db.BillingCheckouts.IgnoreQueryFilters().SingleAsync()).ProviderCheckoutId!);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        asaas.Payments["pay_1"] = new AsaasPayment("pay_1", session, "cus_1", null, null, "PIX", "RECEIVED", 79.90m, today, today, false);
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_1", @event = "PAYMENT_RECEIVED", payment = new { id = "pay_1" } })).StatusCode);
        // A retried delivery changes nothing.
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_1", @event = "PAYMENT_RECEIVED", payment = new { id = "pay_1" } })).StatusCode);

        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.Equal("agent", billing.GetProperty("planCode").GetString());
        Assert.False(billing.GetProperty("expired").GetBoolean());
        Assert.InRange(billing.GetProperty("paidThrough").GetDateTime(), DateTime.UtcNow.AddDays(27), DateTime.UtcNow.AddDays(32));
        Assert.Equal(HttpStatusCode.Created, (await CreateCustomer()).StatusCode);
        await WithDb(async db => Assert.Single(await db.BillingPayments.IgnoreQueryFilters().ToListAsync()));
    }

    [Fact]
    public async Task PaymentWithAnotherValueIsNotAccepted()
    {
        await CatalogTests.Register(client, "pagante-errado");
        await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("essential", "pix"));
        string session = "";
        await WithDb(async db => session = (await db.BillingCheckouts.IgnoreQueryFilters().SingleAsync()).ProviderCheckoutId!);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        asaas.Payments["pay_x"] = new AsaasPayment("pay_x", session, "cus_1", null, null, "PIX", "RECEIVED", 1.00m, today, today, false);

        Assert.NotEqual(HttpStatusCode.OK, (await Webhook(new { id = "evt_x", @event = "PAYMENT_RECEIVED", payment = new { id = "pay_x" } })).StatusCode);
        await WithDb(async db => Assert.Null((await db.Businesses.IgnoreQueryFilters().SingleAsync()).PaidThrough));
    }

    [Fact]
    public async Task WebhookIgnoresOtherProductsAndRejectsWrongToken()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        asaas.Payments["pay_clinic"] = new AsaasPayment("pay_clinic", Guid.NewGuid().ToString(), "cus_9", null, Guid.NewGuid().ToString(), "PIX", "RECEIVED", 99m, today, today, false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Webhook(new { id = "evt_9", @event = "PAYMENT_RECEIVED", payment = new { id = "pay_clinic" } }, "token-errado-token-errado-token-errado")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_9", @event = "PAYMENT_RECEIVED", payment = new { id = "pay_clinic" } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_10", @event = "ACCOUNT_STATUS_UPDATED", accountStatus = new { id = "x" } })).StatusCode);
    }

    [Fact]
    public async Task CardRecurrenceRenewsMonthlyAndCanBeCancelled()
    {
        await CatalogTests.Register(client, "pagante-cartao");
        await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("essential", "card"));
        string session = "";
        await WithDb(async db => session = (await db.BillingCheckouts.IgnoreQueryFilters().SingleAsync()).ProviderCheckoutId!);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        asaas.Subscriptions["sub_1"] = new AsaasSubscription("sub_1", "cus_2", "ACTIVE", "CREDIT_CARD", "MONTHLY", 24.90m, false);
        asaas.Payments["pay_c1"] = new AsaasPayment("pay_c1", session, "cus_2", "sub_1", null, "CREDIT_CARD", "CONFIRMED", 24.90m, today, today, false);
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_c1", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_c1" } })).StatusCode);

        // The next month arrives under the subscription only, without the checkout session.
        var next = today.AddMonths(1);
        asaas.Payments["pay_c2"] = new AsaasPayment("pay_c2", null, "cus_2", "sub_1", null, "CREDIT_CARD", "CONFIRMED", 24.90m, next, next, false);
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_c2", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_c2" } })).StatusCode);
        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.Equal("essential", billing.GetProperty("recurringPlanCode").GetString());
        Assert.InRange(billing.GetProperty("paidThrough").GetDateTime(), DateTime.UtcNow.AddDays(56), DateTime.UtcNow.AddDays(63));

        // A second purchase while the card subscription is active is refused.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("agent", "pix"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/billing/cancel", null)).StatusCode);
        Assert.Equal(["sub_1"], asaas.Cancelled);
        billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.Equal(JsonValueKind.Null, billing.GetProperty("recurringPlanCode").ValueKind);
        Assert.False(billing.GetProperty("expired").GetBoolean());
    }

    [Fact]
    public async Task AnnualAgentPlanCostsTwelveMonthsWithEighteenPercentOffAndCoversAYear()
    {
        await CatalogTests.Register(client, "pagante-anual");
        var plans = (await client.GetFromJsonAsync<JsonElement>("/api/billing")).GetProperty("plans").EnumerateArray().ToList();
        Assert.Equal(786.22m, plans.Single(x => x.GetProperty("code").GetString() == "agent").GetProperty("annualPrice").GetDecimal());
        Assert.Equal(245.02m, plans.Single(x => x.GetProperty("code").GetString() == "essential").GetProperty("annualPrice").GetDecimal());

        // Only plans with a discount have the annual option, and the period must be one of the three.
        await WithDb(db => db.Plans.Where(x => x.Code == "essential").ExecuteUpdateAsync(s => s.SetProperty(x => x.AnnualDiscountPercent, 0)));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("essential", "card", "annual"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("agent", "card", "weekly"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("agent", "card", "annual"))).StatusCode);
        var checkout = Assert.Single(asaas.Created);
        Assert.Equal((12, 786.22m), (checkout.Months, checkout.Amount));

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // A monthly subscription does not pay for an annual checkout.
        asaas.Subscriptions["sub_a"] = new AsaasSubscription("sub_a", "cus_a", "ACTIVE", "CREDIT_CARD", "MONTHLY", 786.22m, false);
        asaas.Payments["pay_a"] = new AsaasPayment("pay_a", checkout.ProviderCheckoutId, "cus_a", "sub_a", null, "CREDIT_CARD", "CONFIRMED", 786.22m, today, today, false);
        Assert.NotEqual(HttpStatusCode.OK, (await Webhook(new { id = "evt_a0", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_a" } })).StatusCode);

        asaas.Subscriptions["sub_a"] = asaas.Subscriptions["sub_a"] with { Cycle = "YEARLY" };
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_a1", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_a" } })).StatusCode);
        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.Equal("agent", billing.GetProperty("planCode").GetString());
        Assert.Equal(12, billing.GetProperty("recurringMonths").GetInt32());
        Assert.InRange(billing.GetProperty("paidThrough").GetDateTime(), DateTime.UtcNow.AddDays(362), DateTime.UtcNow.AddDays(368));
    }

    [Fact]
    public async Task SemiannualCardChargesSixMonthsWithTwelvePercentOffEverySixMonths()
    {
        await CatalogTests.Register(client, "pagante-semestral");
        var plans = (await client.GetFromJsonAsync<JsonElement>("/api/billing")).GetProperty("plans").EnumerateArray().ToList();
        var professional = plans.Single(x => x.GetProperty("code").GetString() == "professional");
        Assert.Equal((44.90m, 237.07m, 12), (professional.GetProperty("monthlyPrice").GetDecimal(), professional.GetProperty("semiannualPrice").GetDecimal(), professional.GetProperty("semiannualDiscountPercent").GetInt32()));

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("professional", "card", "semiannual"))).StatusCode);
        var checkout = Assert.Single(asaas.Created);
        Assert.Equal((6, 237.07m), (checkout.Months, checkout.Amount));

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // A yearly subscription does not pay for a semiannual checkout.
        asaas.Subscriptions["sub_s"] = new AsaasSubscription("sub_s", "cus_s", "ACTIVE", "CREDIT_CARD", "YEARLY", 237.07m, false);
        asaas.Payments["pay_s"] = new AsaasPayment("pay_s", checkout.ProviderCheckoutId, "cus_s", "sub_s", null, "CREDIT_CARD", "CONFIRMED", 237.07m, today, today, false);
        Assert.NotEqual(HttpStatusCode.OK, (await Webhook(new { id = "evt_s0", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_s" } })).StatusCode);

        asaas.Subscriptions["sub_s"] = asaas.Subscriptions["sub_s"] with { Cycle = "SEMIANNUALLY" };
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_s1", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_s" } })).StatusCode);
        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.Equal("professional", billing.GetProperty("planCode").GetString());
        Assert.Equal(6, billing.GetProperty("recurringMonths").GetInt32());
        Assert.InRange(billing.GetProperty("paidThrough").GetDateTime(), DateTime.UtcNow.AddDays(180), DateTime.UtcNow.AddDays(186));
    }

    [Fact]
    public async Task BasicPlanStopsNewQuotesAtTheMonthlyLimit()
    {
        await CatalogTests.Register(client, "basico-limite");
        await WithDb(db => db.Plans.Where(x => x.Code == "essential").ExecuteUpdateAsync(s => s.SetProperty(x => x.MonthlyQuotes, 2)));
        var customer = (await (await CreateCustomer()).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        QuoteRequest Quote() => new(customer, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7), 0, null, [new QuoteItemRequest(null, "Serviço", 1, 100, 0)]);

        var first = await (await client.PostAsJsonAsync("/api/quotes", Quote())).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/quotes", Quote())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/quotes", Quote())).StatusCode);
        var plan = await client.GetFromJsonAsync<JsonElement>("/api/plan");
        Assert.Equal((2, 2), (plan.GetProperty("monthlyQuotes").GetInt32(), plan.GetProperty("quotesUsed").GetInt32()));

        // Deleting a draft does not give the quota back.
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/quotes/{first.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/quotes", Quote())).StatusCode);
        Assert.Equal(2, (await client.GetFromJsonAsync<JsonElement>("/api/plan")).GetProperty("quotesUsed").GetInt32());
        // Parallel creations are serialized by the row lock in PostgreSQL; the shared in-memory SQLite connection
        // used here cannot run parallel transactions, so that part is not covered by this test.

        // Unlimited plans (0) never block.
        await WithDb(db => db.Plans.Where(x => x.Code == "essential").ExecuteUpdateAsync(s => s.SetProperty(x => x.MonthlyQuotes, 0)));
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/quotes", Quote())).StatusCode);
    }

    [Fact]
    public async Task AnnualPixPaysTwelveMonthsAtOnce()
    {
        await CatalogTests.Register(client, "pagante-anual-pix");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("agent", "pix", "annual"))).StatusCode);
        var checkout = Assert.Single(asaas.Created);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        asaas.Payments["pay_ap"] = new AsaasPayment("pay_ap", checkout.ProviderCheckoutId, "cus_ap", null, null, "PIX", "RECEIVED", 786.22m, today, today, false);
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_ap", @event = "PAYMENT_RECEIVED", payment = new { id = "pay_ap" } })).StatusCode);
        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.InRange(billing.GetProperty("paidThrough").GetDateTime(), DateTime.UtcNow.AddDays(362), DateTime.UtcNow.AddDays(368));
        Assert.False(billing.GetProperty("canRenewPix").GetBoolean());
    }

    [Fact]
    public async Task WithdrawalWithinSevenDaysCancelsRenewalRefundsAndEndsThePaidPeriod()
    {
        await CatalogTests.Register(client, "arrependido");
        await ExpireTrial("arrependido");
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>("/api/billing")).GetProperty("withdrawal").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/billing/withdraw", null)).StatusCode);

        await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("agent", "card", "annual"));
        var checkout = Assert.Single(asaas.Created);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        asaas.Subscriptions["sub_w"] = new AsaasSubscription("sub_w", "cus_w", "ACTIVE", "CREDIT_CARD", "YEARLY", 786.22m, false);
        asaas.Payments["pay_w"] = new AsaasPayment("pay_w", checkout.ProviderCheckoutId, "cus_w", "sub_w", null, "CREDIT_CARD", "CONFIRMED", 786.22m, today, today, false);
        await Webhook(new { id = "evt_w", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_w" } });

        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        var withdrawal = billing.GetProperty("withdrawal");
        Assert.Equal(786.22m, withdrawal.GetProperty("amount").GetDecimal());
        Assert.InRange(withdrawal.GetProperty("until").GetDateTime(), DateTime.UtcNow.AddDays(7), DateTime.UtcNow.AddDays(8.1));
        Assert.Equal(HttpStatusCode.Created, (await CreateCustomer()).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/billing/withdraw", null)).StatusCode);
        Assert.Equal(["sub_w"], asaas.Cancelled);
        Assert.Equal(["pay_w"], asaas.Refunded);
        billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.Equal(JsonValueKind.Null, billing.GetProperty("paidThrough").ValueKind);
        Assert.Equal(JsonValueKind.Null, billing.GetProperty("recurringPlanCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, billing.GetProperty("withdrawal").ValueKind);
        Assert.True(billing.GetProperty("expired").GetBoolean());
        Assert.Equal(HttpStatusCode.PaymentRequired, (await CreateCustomer()).StatusCode);

        // Asaas then reports the refund: nothing comes back, and a second request has nothing left to refund.
        Assert.Equal(HttpStatusCode.OK, (await Webhook(new { id = "evt_w2", @event = "PAYMENT_REFUNDED", payment = new { id = "pay_w" } })).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>("/api/billing")).GetProperty("paidThrough").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/billing/withdraw", null)).StatusCode);
        Assert.Single(asaas.Refunded);
    }

    [Fact]
    public async Task WithdrawalIsRefusedAfterSevenDays()
    {
        await CatalogTests.Register(client, "fora-do-prazo");
        await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("essential", "pix"));
        var checkout = Assert.Single(asaas.Created);
        var paid = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-9));
        asaas.Payments["pay_old"] = new AsaasPayment("pay_old", checkout.ProviderCheckoutId, "cus_o", null, null, "PIX", "RECEIVED", 24.90m, paid, paid, false);
        await Webhook(new { id = "evt_old", @event = "PAYMENT_RECEIVED", payment = new { id = "pay_old" } });

        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>("/api/billing")).GetProperty("withdrawal").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync("/api/billing/withdraw", null)).StatusCode);
        Assert.Empty(asaas.Refunded);
    }

    [Fact]
    public async Task AdminCanGrantTrialOrRemoveTheLimit()
    {
        await CatalogTests.Register(client, "cliente-trial");
        await ExpireTrial("cliente-trial");
        Guid businessId = default;
        await WithDb(async db => businessId = await db.Businesses.IgnoreQueryFilters().Select(x => x.Id).SingleAsync());
        await CatalogTests.Register(client, "admin-trial");
        await WithDb(db => db.Users.Where(x => x.Email == "admin-trial@example.com").ExecuteUpdateAsync(s => s.SetProperty(x => x.IsAdmin, true)));
        await CatalogTests.Login(client, "admin-trial");

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/admin/businesses/{businessId}/access", new BusinessAccessRequest("trial"))).StatusCode);
        await WithDb(async db => Assert.True((await db.Businesses.IgnoreQueryFilters().SingleAsync(x => x.Id == businessId)).TrialEndsAt > DateTime.UtcNow.AddDays(6)));
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/admin/businesses/{businessId}/access", new BusinessAccessRequest("unlimited"))).StatusCode);
        await WithDb(async db => Assert.Null((await db.Businesses.IgnoreQueryFilters().SingleAsync(x => x.Id == businessId)).TrialEndsAt));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/admin/businesses/{businessId}/access", new BusinessAccessRequest("x"))).StatusCode);
    }

    [Fact]
    public async Task PlatformAdminIsNeverChargedEvenAfterTheTrialEnds()
    {
        await CatalogTests.Register(client, "admin-isento");
        await ExpireTrial("admin-isento");
        await WithDb(db => db.Users.Where(x => x.Email == "admin-isento@example.com").ExecuteUpdateAsync(s => s.SetProperty(x => x.IsAdmin, true)));
        await CatalogTests.Login(client, "admin-isento");

        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.True(billing.GetProperty("exempt").GetBoolean());
        Assert.True(billing.GetProperty("unlimited").GetBoolean());
        Assert.False(billing.GetProperty("expired").GetBoolean());
        Assert.False(billing.GetProperty("onTrial").GetBoolean());
        Assert.False(billing.GetProperty("checkoutAvailable").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("essential", "pix"))).StatusCode);
        Assert.Empty(asaas.Created);
    }
}
