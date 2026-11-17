using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;

namespace Orcai.Tests;

public sealed class QuoteLifecycleTests
{
    private sealed record Sent(Guid Id, string Token);

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode) throw new Exception(response.StatusCode + ": " + await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static async Task<Guid> Customer(HttpClient client) =>
        (await Json(await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Maria Cliente", "123", "maria@cliente.test", "11999998888", null, "Rua Interna 1", "NOTA INTERNA")))).GetProperty("id").GetGuid();
    private static QuoteRequest Request(Guid customer, params QuoteItemRequest[] items) =>
        new(customer, BusinessDate.Today.AddDays(7), 0, null, items.Length > 0 ? [.. items] : [new(null, "Serviço", 1, 100, 0)]);
    private static async Task<Sent> SendQuote(HttpClient client, Guid customer, params QuoteItemRequest[] items)
    {
        var quote = await Json(await client.PostAsJsonAsync("/api/quotes", Request(customer, items)));
        var id = quote.GetProperty("id").GetGuid();
        await Json(await client.PostAsync($"/api/quotes/{id}/send", null));
        return new(id, quote.GetProperty("publicToken").GetString()!);
    }
    private static async Task Expire(ApiFactory root, Guid id)
    {
        using var scope = root.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Quotes.IgnoreQueryFilters().Where(x => x.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpirationDate, BusinessDate.Today.AddDays(-1)));
    }
    private static Task<HttpResponseMessage> Renew(HttpClient client, Guid id, DateOnly date) =>
        client.PostAsJsonAsync($"/api/quotes/{id}/renew", new QuoteRenewRequest(date));

    [Fact]
    public async Task CancelledQuoteCanNoLongerBeAnswered()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "cancela");
        var customer = await Customer(client);
        var quote = await SendQuote(client, customer);

        var cancelled = await Json(await client.PostAsync($"/api/quotes/{quote.Id}/cancel", null));
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/quotes/{quote.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/quotes/{quote.Id}/send", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Renew(client, quote.Id, BusinessDate.Today.AddDays(9))).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/public/quotes/{quote.Token}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/public/quotes/{quote.Token}/reject", null)).StatusCode);
        // The customer gets an explanation and it does not count as a view.
        Assert.Equal("Cancelled", (await Json(await client.GetAsync($"/api/public/quotes/{quote.Token}"))).GetProperty("status").GetString());

        var filtered = await client.GetFromJsonAsync<JsonElement>("/api/quotes?status=Cancelled");
        Assert.Equal(quote.Id, filtered.EnumerateArray().Single().GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task CancellingKeepsTheLeadOpenForTheNextQuote()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "lead-cancela");
        var customer = await Customer(client);
        var first = await SendQuote(client, customer);
        await Json(await client.PostAsync($"/api/quotes/{first.Id}/cancel", null));
        var second = await SendQuote(client, customer);

        using var scope = root.Services.CreateScope();
        var lead = await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Leads.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(second.Id, lead.QuoteId);
        Assert.Equal(LeadStage.Proposal, lead.Stage);
    }

    [Fact]
    public async Task OnlyQuotesWaitingForAnAnswerCanBeCancelledOrRenewed()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "regras");
        var customer = await Customer(client);
        var draft = await Json(await client.PostAsJsonAsync("/api/quotes", Request(customer)));
        var draftId = draft.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/quotes/{draftId}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Renew(client, draftId, BusinessDate.Today.AddDays(9))).StatusCode);

        var approved = await SendQuote(client, customer);
        await Json(await client.PostAsync($"/api/public/quotes/{approved.Token}/approve", null));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/quotes/{approved.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Renew(client, approved.Id, BusinessDate.Today.AddDays(9))).StatusCode);
    }

    [Fact]
    public async Task ExpiredQuoteComesBackWithRenewalOnTheSameLink()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "renova");
        var quote = await SendQuote(client, await Customer(client));
        await Expire(root, quote.Id);
        Assert.Equal("Expired", (await Json(await client.GetAsync($"/api/quotes/{quote.Id}"))).GetProperty("status").GetString());
        var send = await client.PostAsync($"/api/quotes/{quote.Id}/send", null);
        Assert.Equal(HttpStatusCode.Conflict, send.StatusCode);
        Assert.Contains("Renove", await send.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/public/quotes/{quote.Token}/approve", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await Renew(client, quote.Id, BusinessDate.Today.AddDays(-1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Renew(client, quote.Id, BusinessDate.Today.AddYears(6))).StatusCode);
        var renewed = await Json(await Renew(client, quote.Id, BusinessDate.Today.AddDays(10)));
        Assert.Equal("Sent", renewed.GetProperty("status").GetString());
        Assert.Equal(BusinessDate.Today.AddDays(10), DateOnly.Parse(renewed.GetProperty("expirationDate").GetString()!));
        Assert.Equal("Approved", (await Json(await client.PostAsync($"/api/public/quotes/{quote.Token}/approve", null))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task OtherBusinessCannotCancelOrRenew()
    {
        using var root = new ApiFactory(); using var owner = root.CreateReadyClient(); using var other = root.CreateClient();
        await CatalogTests.Register(owner, "dona"); await CatalogTests.Register(other, "intrusa");
        var quote = await SendQuote(owner, await Customer(owner));
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/quotes/{quote.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Renew(other, quote.Id, BusinessDate.Today.AddDays(9))).StatusCode);
    }

    [Fact]
    public async Task ItemsKeepTheirOrderEvenWithIdenticalTimes()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "ordem");
        string[] names = ["Primeiro", "Segundo", "Terceiro", "Quarto", "Quinto"];
        var quote = await SendQuote(client, await Customer(client), names.Select(x => new QuoteItemRequest(null, x, 1, 10, 0)).ToArray());
        using (var scope = root.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().QuoteItems.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedAt, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)));

        static string[] Order(JsonElement x) => x.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("description").GetString()!).ToArray();
        Assert.Equal(names, Order(await Json(await client.GetAsync($"/api/quotes/{quote.Id}"))));
        Assert.Equal(names, Order(await Json(await client.GetAsync($"/api/public/quotes/{quote.Token}"))));
        Assert.Equal(names, Order(await Json(await client.PostAsync($"/api/quotes/{quote.Id}/duplicate", null))));
    }

    [Fact]
    public async Task DuplicateKeepsCatalogLinkOnlyForProductsStillSold()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "duplica");
        var sold = (await Json(await client.PostAsJsonAsync("/api/products", new ProductRequest("Ativo", null, "un", 10)))).GetProperty("id").GetGuid();
        var retired = (await Json(await client.PostAsJsonAsync("/api/products", new ProductRequest("Fora de linha", null, "un", 10)))).GetProperty("id").GetGuid();
        var quote = await SendQuote(client, await Customer(client), new QuoteItemRequest(sold, "Ativo", 1, 10, 0), new QuoteItemRequest(retired, "Fora de linha", 1, 10, 0));
        using (var scope = root.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Products.IgnoreQueryFilters().Where(x => x.Id == retired).ExecuteUpdateAsync(s => s.SetProperty(x => x.Active, false));

        var copy = (await Json(await client.PostAsync($"/api/quotes/{quote.Id}/duplicate", null))).GetProperty("items");
        Assert.Equal(sold, copy[0].GetProperty("productServiceId").GetGuid());
        Assert.Equal(JsonValueKind.Null, copy[1].GetProperty("productServiceId").ValueKind);
        Assert.Equal("Fora de linha", copy[1].GetProperty("description").GetString());
    }

    [Fact]
    public async Task ExtraFieldsReachTheCustomerExceptInternalNotesAndHiddenPrices()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "campos");
        var request = new QuoteRequest(await Customer(client), BusinessDate.Today.AddDays(7), 10, null,
            [new(null, "Pintura", 2, 100, 0), new(null, "Massa", 1, 50, 5)],
            Title: "  Reforma da sala ", DeliveryDays: 5, Shipping: 30, Terms: "50% na aprovação", InternalNotes: "MARGEM APERTADA", HideItemPrices: true);
        var created = await Json(await client.PostAsJsonAsync("/api/quotes", request));
        var id = created.GetProperty("id").GetGuid();
        // 200 + 45 of items, minus 10 of discount, plus 30 of shipping.
        Assert.Equal(265m, created.GetProperty("total").GetDecimal());
        Assert.Equal("Reforma da sala", created.GetProperty("title").GetString());
        Assert.Equal("MARGEM APERTADA", created.GetProperty("internalNotes").GetString());
        Assert.Contains(id, (await Json(await client.GetAsync("/api/quotes?search=reforma"))).EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));

        await Json(await client.PostAsync($"/api/quotes/{id}/send", null));
        var response = await client.GetAsync($"/api/public/quotes/{created.GetProperty("publicToken").GetString()}");
        var body = await response.Content.ReadAsStringAsync();
        var seen = JsonDocument.Parse(body).RootElement;
        Assert.DoesNotContain("MARGEM", body);
        Assert.Equal(265m, seen.GetProperty("total").GetDecimal());
        Assert.Equal(30m, seen.GetProperty("shipping").GetDecimal());
        Assert.Equal(5, seen.GetProperty("deliveryDays").GetInt32());
        Assert.Equal("50% na aprovação", seen.GetProperty("terms").GetString());
        Assert.All(seen.GetProperty("items").EnumerateArray(), x => { Assert.Equal(0m, x.GetProperty("unitPrice").GetDecimal()); Assert.Equal(0m, x.GetProperty("total").GetDecimal()); });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/quotes/{id}/pdf")).StatusCode);

        var copy = await Json(await client.PostAsync($"/api/quotes/{id}/duplicate", null));
        Assert.Equal("Reforma da sala", copy.GetProperty("title").GetString());
        Assert.Equal(265m, copy.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task ItemTypedByHandCanBeKeptInTheCatalogOnce()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "catalogo");
        var customer = await Customer(client);
        QuoteRequest Quote() => Request(customer, new QuoteItemRequest(null, "Troca de torneira", 2, 80, 0, SaveToCatalog: true), new QuoteItemRequest(null, "troca de torneira", 1, 80, 0, SaveToCatalog: true), new QuoteItemRequest(null, "Visita", 1, 50, 0));
        var first = (await Json(await client.PostAsJsonAsync("/api/quotes", Quote()))).GetProperty("items");
        var second = (await Json(await client.PostAsJsonAsync("/api/quotes", Quote()))).GetProperty("items");

        var products = (await Json(await client.GetAsync("/api/products"))).EnumerateArray().ToArray();
        var saved = Assert.Single(products);
        Assert.Equal("Troca de torneira", saved.GetProperty("name").GetString());
        Assert.Equal(80m, saved.GetProperty("unitPrice").GetDecimal());
        foreach (var items in new[] { first, second })
        {
            Assert.Equal(saved.GetProperty("id").GetGuid(), items[0].GetProperty("productServiceId").GetGuid());
            Assert.Equal(saved.GetProperty("id").GetGuid(), items[1].GetProperty("productServiceId").GetGuid());
            Assert.Equal(JsonValueKind.Null, items[2].GetProperty("productServiceId").ValueKind);
        }
    }

    private sealed class CapturingRenderer : IQuoteDocumentRenderer
    {
        public Customer? Customer { get; private set; }
        public Task<byte[]> Render(Quote quote, Business business, Customer customer, CancellationToken ct)
        {
            Customer = customer;
            return Task.FromResult("%PDF"u8.ToArray());
        }
    }

    [Fact]
    public async Task PublicPdfHidesCustomerContactAndChangesNothing()
    {
        using var root = new ApiFactory(); root.CreateReadyClient().Dispose();
        var renderer = new CapturingRenderer();
        using var factory = root.WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<IQuoteDocumentRenderer>(); s.AddSingleton<IQuoteDocumentRenderer>(renderer); }));
        using var client = factory.CreateClient();
        await CatalogTests.Register(client, "pdf-publico");
        var customer = await Customer(client);
        var draft = await Json(await client.PostAsJsonAsync("/api/quotes", Request(customer)));
        var quote = await SendQuote(client, customer);
        client.DefaultRequestHeaders.Authorization = null;

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/public/quotes/{draft.GetProperty("publicToken").GetString()}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/public/quotes/{new string('f', 64)}/pdf")).StatusCode);

        var response = await client.GetAsync($"/api/public/quotes/{quote.Token}/pdf");
        response.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("Maria Cliente", renderer.Customer!.Name);
        Assert.Null(renderer.Customer.Document);
        Assert.Null(renderer.Customer.Email);
        Assert.Null(renderer.Customer.Phone);
        Assert.Null(renderer.Customer.Address);
        Assert.Null(renderer.Customer.Notes);

        using var scope = factory.Services.CreateScope();
        Assert.Equal(QuoteStatus.Sent, (await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Quotes.IgnoreQueryFilters().SingleAsync(x => x.Id == quote.Id)).Status);
    }

    [Fact]
    public async Task PublicPdfHasItsOwnLimitAndRealFile()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "pdf-limite");
        var quote = await SendQuote(client, await Customer(client));
        client.DefaultRequestHeaders.Authorization = null;
        var first = await client.GetAsync($"/api/public/quotes/{quote.Token}/pdf");
        first.EnsureSuccessStatusCode();
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString((await first.Content.ReadAsByteArrayAsync())[..4]));
        for (var i = 0; i < 9; i++) await client.GetAsync($"/api/public/quotes/{quote.Token}/pdf");
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync($"/api/public/quotes/{quote.Token}/pdf")).StatusCode);
        // Reading the quote is still allowed.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/public/quotes/{quote.Token}")).StatusCode);
    }

    [Fact]
    public async Task DashboardIgnoresCancelledAndOldPaidCharges()
    {
        using var root = new ApiFactory(); using var client = root.CreateReadyClient();
        await CatalogTests.Register(client, "painel");
        var customer = await Customer(client);
        var kept = await SendQuote(client, customer);
        var cancelled = await SendQuote(client, customer);
        await Json(await client.PostAsync($"/api/quotes/{cancelled.Id}/cancel", null));

        var summary = await client.GetFromJsonAsync<JsonElement>("/api/dashboard/summary");
        Assert.Equal(100, summary.GetProperty("totalQuoted").GetDecimal());
        Assert.Equal(100, summary.GetProperty("pendingAmount").GetDecimal());
        Assert.Equal(1, summary.GetProperty("numberOfQuotes").GetInt32());

        await Json(await client.PostAsync($"/api/public/quotes/{kept.Token}/approve", null));
        var charge = await Json(await client.PostAsJsonAsync("/api/charges", new ChargeRequest(kept.Id, BusinessDate.Today.AddDays(5))));
        await Json(await client.PostAsJsonAsync($"/api/charges/{charge.GetProperty("id").GetGuid()}/mark-paid", new PaymentRequest(PaymentMethod.Pix)));
        Assert.Equal(100, (await client.GetFromJsonAsync<JsonElement>("/api/dashboard/summary")).GetProperty("receivedAmount").GetDecimal());
        using (var scope = root.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Charges.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.PaidAt, DateTime.UtcNow.AddMonths(-3)));
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/dashboard/summary")).GetProperty("receivedAmount").GetDecimal());
    }

    [Fact]
    public async Task MigrationNumbersExistingItemsByTheirOrder()
    {
        var server = Environment.GetEnvironmentVariable("ORCAI_TEST_POSTGRES");
        if (string.IsNullOrEmpty(server)) return; // Migrations only run on PostgreSQL.
        var options = new DbContextOptionsBuilder<OrcaiDbContext>().UseNpgsql($"{server};Database=orcai_test_{Guid.NewGuid():N}").Options;
        await using var db = new OrcaiDbContext(options, new CurrentTenant());
        try
        {
            var migrator = db.GetService<IMigrator>();
            var all = db.Database.GetMigrations().ToList();
            var target = all.Single(x => x.EndsWith("_QuoteCancelAndItemPosition"));
            await migrator.MigrateAsync(all[all.IndexOf(target) - 1]);
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Users" ("Id", "CreatedAt", "Name", "Email", "PasswordHash", "IsAdmin") VALUES ('00000000-0000-0000-0000-000000000001', NOW(), 'U', 'u@example.com', '', FALSE);
                INSERT INTO "Businesses" ("Id", "CreatedAt", "OwnerId", "Name", "Email", "NextQuoteNumber") VALUES ('00000000-0000-0000-0000-000000000002', NOW(), '00000000-0000-0000-0000-000000000001', 'B', 'u@example.com', 2);
                INSERT INTO "Customers" ("Id", "CreatedAt", "BusinessId", "Name") VALUES ('00000000-0000-0000-0000-000000000003', NOW(), '00000000-0000-0000-0000-000000000002', 'C');
                INSERT INTO "Quotes" ("Id", "CreatedAt", "BusinessId", "CustomerId", "Number", "Status", "IssueDate", "ExpirationDate", "Subtotal", "Discount", "Total", "PublicToken", "UpdatedAt", "Version") VALUES
                ('00000000-0000-0000-0000-000000000004', NOW(), '00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-000000000003', 'ORC-1', 'Sent', CURRENT_DATE, CURRENT_DATE, 3, 0, 3, repeat('a', 64), NOW(), gen_random_uuid());
                INSERT INTO "QuoteItems" ("Id", "CreatedAt", "BusinessId", "QuoteId", "Description", "Quantity", "UnitPrice", "Discount", "Total") VALUES
                ('00000000-0000-0000-0000-00000000000a', '2026-01-03', '00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-000000000004', 'Terceiro', 1, 1, 0, 1),
                ('00000000-0000-0000-0000-00000000000b', '2026-01-01', '00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-000000000004', 'Primeiro', 1, 1, 0, 1),
                ('00000000-0000-0000-0000-00000000000c', '2026-01-02', '00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-000000000004', 'Segundo', 1, 1, 0, 1);
                """);
            await migrator.MigrateAsync(target);
            var items = await db.QuoteItems.IgnoreQueryFilters().OrderBy(x => x.Position).ToListAsync();
            Assert.Equal(["Primeiro", "Segundo", "Terceiro"], items.Select(x => x.Description));
            Assert.Equal([0, 1, 2], items.Select(x => x.Position));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
