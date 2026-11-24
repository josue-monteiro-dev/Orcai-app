using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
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
using Orcai.Infrastructure.Services;

namespace Orcai.Tests;

/// <summary>Trial e-mails, payment problems, the platform CRM funnel, referrals and the starter catalog by trade.</summary>
public sealed class GrowthTests : IDisposable
{
    private const string Password = "uma-senha-segura-2026";

    private sealed class FakeEmail : IEmailSender
    {
        public ConcurrentQueue<(string To, string Subject, string Body)> Sent { get; } = new();
        public Task Send(string recipient, string subject, string body, CancellationToken ct)
        {
            Sent.Enqueue((recipient, subject, body));
            return Task.CompletedTask;
        }
    }

    private readonly ApiFactory root = new();
    private readonly WebApplicationFactory<Program> factory;
    private readonly FakeEmail mail = new();
    private readonly FakeAsaas asaas = new();
    private readonly HttpClient client;

    public GrowthTests()
    {
        factory = root.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(mail);
            services.RemoveAll<IAsaasClient>();
            services.AddSingleton<IAsaasClient>(asaas);
        }));
        client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Database.EnsureCreated();
    }

    public void Dispose() { client.Dispose(); factory.Dispose(); root.Dispose(); }

    private async Task<AuthResponse> Register(string email, string business, string? segment = null, string? referral = null)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Ana Souza", email, Password, business, segment, referral));
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth;
    }

    private async Task<T> Db<T>(Func<OrcaiDbContext, ICurrentTenant, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        var result = await action(scope.ServiceProvider.GetRequiredService<OrcaiDbContext>(), scope.ServiceProvider.GetRequiredService<ICurrentTenant>());
        await scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync("*");
        return result;
    }

    private Task<Guid> BusinessId(string name) => Db((db, _) => db.Businesses.IgnoreQueryFilters().Where(x => x.Name == name).Select(x => x.Id).SingleAsync());

    private Task Update(string name, Action<Business> change) => Db(async (db, tenant) =>
    {
        tenant.BusinessId = await db.Businesses.IgnoreQueryFilters().Where(x => x.Name == name).Select(x => x.Id).SingleAsync();
        change(await db.Businesses.SingleAsync());
        return await db.SaveChangesAsync();
    });

    /// <summary>A confirmed plan charge paid <paramref name="daysAgo"/> days ago.</summary>
    private Task Paid(string name, int daysAgo) => Db(async (db, tenant) =>
    {
        var id = await db.Businesses.IgnoreQueryFilters().Where(x => x.Name == name).Select(x => x.Id).SingleAsync();
        tenant.BusinessId = id;
        var paidAt = DateTime.UtcNow.AddDays(-daysAgo);
        var checkout = new BillingCheckout { BusinessId = id, PlanCode = "essential", Method = BillingMethod.Pix, Amount = 24.90m, Status = BillingCheckoutStatus.Paid, PaidAt = paidAt, CycleStartsAt = paidAt };
        db.BillingCheckouts.Add(checkout);
        db.BillingPayments.Add(new BillingPayment { BusinessId = id, CheckoutId = checkout.Id, ProviderPaymentId = "pay_" + Guid.NewGuid(), Status = "RECEIVED", Amount = 24.90m, PaidAt = paidAt, CoverageStartsAt = paidAt, CoverageEndsAt = paidAt.AddMonths(1) });
        var business = await db.Businesses.SingleAsync();
        business.PaidThrough = paidAt.AddMonths(1);
        return await db.SaveChangesAsync();
    });

    private Lifecycle Lifecycle => factory.Services.GetRequiredService<Lifecycle>();

    [Fact]
    public async Task SignUpWithATradeStartsWithItsCatalog()
    {
        await Register("ar@example.com", "Clima Bebedouro", "refrigeracao");
        var products = await client.GetFromJsonAsync<JsonElement>("/api/products");
        Assert.Equal(BusinessSegments.All["refrigeracao"].Items.Length, products.GetArrayLength());
        Assert.Contains(products.EnumerateArray(), x => x.GetProperty("name").GetString() == "Limpeza e higienização de split");

        await Register("outro@example.com", "Sem Área", "astronauta");
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/products")).GetArrayLength());
    }

    [Fact]
    public async Task ReferrerEarnsAFreeMonthOnlyAfterTheWithdrawalPeriod()
    {
        await Register("indica@example.com", "Quem Indica");
        var referral = await client.GetFromJsonAsync<JsonElement>("/api/referral");
        var code = referral.GetProperty("code").GetString()!;
        Assert.Equal(8, code.Length);

        await Register("indicada@example.com", "Indicada", referral: code.ToLowerInvariant());
        var referrer = await BusinessId("Quem Indica");
        Assert.Equal(referrer, await Db((db, _) => db.Businesses.IgnoreQueryFilters().Where(x => x.Name == "Indicada").Select(x => x.ReferredByBusinessId).SingleAsync()));

        // Paid 3 days ago: still inside the 7 days in which the purchase can be undone.
        await Paid("Indicada", 3);
        await Lifecycle.ReferralRewards(DateTime.UtcNow, default);
        Assert.Null(await Db((db, _) => db.Businesses.IgnoreQueryFilters().Where(x => x.Id == referrer).Select(x => x.BonusUntil).SingleAsync()));

        // Past the period: one month on top of the referrer's trial, granted once.
        var later = DateTime.UtcNow.AddDays(6);
        await Lifecycle.ReferralRewards(later, default);
        await Lifecycle.ReferralRewards(later, default);
        var trialEnd = await Db((db, _) => db.Businesses.IgnoreQueryFilters().Where(x => x.Id == referrer).Select(x => x.TrialEndsAt!.Value).SingleAsync());
        var bonus = await Db((db, _) => db.Businesses.IgnoreQueryFilters().Where(x => x.Id == referrer).Select(x => x.BonusUntil).SingleAsync());
        Assert.Equal(trialEnd.AddMonths(1), bonus);
        Assert.Equal(1, await Db((db, _) => db.AppNotifications.IgnoreQueryFilters().CountAsync(x => x.BusinessId == referrer && x.Type == AppNotificationType.ReferralReward)));
        Assert.Single(mail.Sent, x => x.Subject == "Você ganhou 1 mês grátis no Orçaí");

        // The free month keeps the referrer working after the trial.
        await Update("Quem Indica", b => b.TrialEndsAt = DateTime.UtcNow.AddMinutes(-1));
        await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("indica@example.com", Password));
        var login = await (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("indica@example.com", Password))).Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Maria", null, null, null, null, null, null))).StatusCode);
        var billing = await client.GetFromJsonAsync<JsonElement>("/api/billing");
        Assert.False(billing.GetProperty("expired").GetBoolean());
    }

    [Fact]
    public async Task AdminHearsAboutEachNewSignupOnce()
    {
        await Register("novo@example.com", "Clima Novo", "refrigeracao");
        var now = DateTime.UtcNow;

        await Lifecycle.AdminSignupNotices(now, default);
        await Lifecycle.AdminSignupNotices(now.AddMinutes(15), default);
        var notice = Assert.Single(mail.Sent);
        Assert.Equal(PlatformAdmin.DefaultEmail, notice.To);
        Assert.Equal("Novo cliente no Orçaí: Clima Novo", notice.Subject);
        Assert.Contains("novo@example.com", notice.Body);
        Assert.Contains("refrigeracao", notice.Body);

        // Accounts older than the window are left alone, so a first run does not mail about every existing business.
        await Register("antigo@example.com", "Conta Antiga");
        await Update("Conta Antiga", b => b.CreatedAt = DateTime.UtcNow.AddDays(-3));
        await Lifecycle.AdminSignupNotices(DateTime.UtcNow, default);
        Assert.Single(mail.Sent);
    }

    [Fact]
    public async Task TrialEmailsGoOutOnceAtEachMoment()
    {
        await Register("teste@example.com", "Em Teste");
        var now = DateTime.UtcNow;

        // Just signed up: nothing yet. A day later without quotes: the first-quote nudge, once.
        await Lifecycle.TrialEmails(now, default);
        Assert.Empty(mail.Sent);
        await Lifecycle.TrialEmails(now.AddDays(1), default);
        await Lifecycle.TrialEmails(now.AddDays(1), default);
        Assert.Single(mail.Sent, x => x.Subject.Contains("primeiro orçamento"));

        await Lifecycle.TrialEmails(now.AddDays(5.5), default);
        Assert.Single(mail.Sent, x => x.Subject.Contains("acaba em 2 dias"));
        await Lifecycle.TrialEmails(now.AddDays(7.5), default);
        await Lifecycle.TrialEmails(now.AddDays(8), default);
        var ended = Assert.Single(mail.Sent, x => x.Subject.Contains("terminou"));
        Assert.Equal("teste@example.com", ended.To);
        Assert.Contains("/app/plan", ended.Body);
        Assert.Equal(3, mail.Sent.Count);

        // Paying accounts get no trial reminders.
        await Register("pago@example.com", "Já Pagou");
        await Paid("Já Pagou", 0);
        await Lifecycle.TrialEmails(now.AddDays(1), default);
        Assert.DoesNotContain(mail.Sent, x => x.To == "pago@example.com");
    }

    [Fact]
    public async Task PlatformCrmFollowsUseAndPayment()
    {
        var admin = await Register("eaglejosue@gmail.com", "JKLG Labs");
        await Register("ativa@example.com", "Ativa");
        var customer = (await (await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Cliente", null, null, null, null, null, null))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var quote = (await (await client.PostAsJsonAsync("/api/quotes", new QuoteRequest(customer, BusinessDate.Today.AddDays(10), 0, null, [new QuoteItemRequest(null, "Serviço", 1, 100, 0)]))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsync($"/api/quotes/{quote}/send", null)).EnsureSuccessStatusCode();
        await Register("parada@example.com", "Parada");
        await Update("Parada", b => b.TrialEndsAt = DateTime.UtcNow.AddDays(-10));
        await Register("cliente@example.com", "Pagante");
        await Paid("Pagante", 1);

        await Lifecycle.PlatformStages(DateTime.UtcNow, default);
        var stages = await Db((db, _) => (
            from lead in db.Leads.IgnoreQueryFilters()
            join c in db.Customers.IgnoreQueryFilters() on lead.CustomerId equals c.Id
            select new { c.Name, lead.Stage, lead.LostReason }).ToListAsync());
        Assert.Equal(LeadStage.Qualified, stages.Single(x => x.Name == "Ativa").Stage);
        Assert.Equal(LeadStage.Won, stages.Single(x => x.Name == "Pagante").Stage);
        var lost = stages.Single(x => x.Name == "Parada");
        Assert.Equal((LeadStage.Lost, "Teste encerrado sem assinatura"), (lost.Stage, lost.LostReason));

        // Indicators for the platform owner.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var metrics = await client.GetFromJsonAsync<JsonElement>("/api/admin/metrics");
        Assert.Equal(3, metrics.GetProperty("businesses").GetInt32());
        Assert.Equal(1, metrics.GetProperty("paying").GetInt32());
        Assert.Equal(24.90m, metrics.GetProperty("mrr").GetDecimal());
        // The platform CRM customers in the owner's business are not counted.
        Assert.Equal(1, metrics.GetProperty("customers").GetInt32());
        Assert.Equal(1, metrics.GetProperty("newCustomersLast30Days").GetInt32());
    }

    [Fact]
    public async Task RefusedCardRenewalWarnsTheOwnerOnce()
    {
        await Register("cartao@example.com", "Cartão Recusado");
        await client.PostAsJsonAsync("/api/billing/checkout", new StartCheckoutRequest("essential", "card"));
        var checkout = Assert.Single(asaas.Created);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        asaas.Subscriptions["sub_o"] = new AsaasSubscription("sub_o", "cus_o", "ACTIVE", "CREDIT_CARD", "MONTHLY", 24.90m, false);
        asaas.Payments["pay_o1"] = new AsaasPayment("pay_o1", checkout.ProviderCheckoutId, "cus_o", "sub_o", null, "CREDIT_CARD", "CONFIRMED", 24.90m, today, today, false);
        await Webhook("evt_o1", "PAYMENT_CONFIRMED", "pay_o1");

        var next = today.AddMonths(1);
        asaas.Payments["pay_o2"] = new AsaasPayment("pay_o2", null, "cus_o", "sub_o", null, "CREDIT_CARD", "OVERDUE", 24.90m, next, null, false, "https://www.asaas.com/i/abc");
        Assert.Equal(HttpStatusCode.OK, (await Webhook("evt_o2", "PAYMENT_OVERDUE", "pay_o2")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Webhook("evt_o3", "PAYMENT_OVERDUE", "pay_o2")).StatusCode);

        var email = Assert.Single(mail.Sent);
        Assert.Contains("R$ 24,90", email.Body);
        Assert.Contains("https://www.asaas.com/i/abc", email.Body);
        Assert.Equal(1, await Db((db, _) => db.AppNotifications.IgnoreQueryFilters().CountAsync(x => x.Type == AppNotificationType.SubscriptionPaymentFailed)));
    }

    private async Task<HttpResponseMessage> Webhook(string id, string type, string payment)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/asaas") { Content = JsonContent.Create(new { id, @event = type, payment = new { id = payment } }) };
        request.Headers.Add("asaas-access-token", FakeAsaas.Token);
        return await client.SendAsync(request);
    }
}
