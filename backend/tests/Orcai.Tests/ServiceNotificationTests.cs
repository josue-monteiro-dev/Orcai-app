using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;

namespace Orcai.Tests;

public sealed class ServiceNotificationTests
{
    [Fact]
    public async Task ServiceCollectsValidationErrorsWithoutSavingAndScopesNotifications()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "notifications");
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<OrcaiDbContext>();
            Assert.Same(db, services.GetRequiredService<IApplicationDbContext>());
            services.GetRequiredService<CurrentTenant>().BusinessId = await db.Businesses.IgnoreQueryFilters().Select(x => x.Id).SingleAsync();
            var notifications = services.GetRequiredService<INotificationContext>();
            var service = services.GetRequiredService<ICatalogService>();

            var result = await service.CreateProduct(new ProductRequest("", null, "", -1), default);

            Assert.Equal(ServiceOutcome.Invalid, result.Outcome);
            Assert.Contains(notifications.Items, x => x.Key == "Name");
            Assert.Contains(notifications.Items, x => x.Key == "Unit");
            Assert.Contains(notifications.Items, x => x.Key == "UnitPrice");
            Assert.Empty(await db.Products.ToListAsync());

            // A failed operation cannot accidentally be followed by a write in the same scope.
            var blocked = await service.CreateProduct(new ProductRequest("Válido", null, "un", 10), default);
            Assert.Equal(ServiceOutcome.Invalid, blocked.Outcome);
            Assert.Empty(await db.Products.ToListAsync());
        }
        using var nextScope = factory.Services.CreateScope();
        Assert.False(nextScope.ServiceProvider.GetRequiredService<INotificationContext>().HasNotifications);
    }

    [Fact]
    public async Task InvalidReferencesReturnAllFieldsAndDoNotConsumeQuoteNumber()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "references");
        var request = new QuoteRequest(Guid.NewGuid(), BusinessDate.Today.AddDays(7), 0, null,
            [new QuoteItemRequest(Guid.NewGuid(), "Serviço", 1, 100, 0)]);

        var response = await client.PostAsJsonAsync("/api/quotes", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("errors").TryGetProperty("CustomerId", out _));
        Assert.True(body.GetProperty("errors").TryGetProperty("Items", out _));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        Assert.Empty(await db.Quotes.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(1, await db.Businesses.IgnoreQueryFilters().Select(x => x.NextQuoteNumber).SingleAsync());

        // Next HTTP request has a fresh notification context.
        var valid = await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Cliente válido", null, null, null, null, null, null));
        Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
    }

    [Fact]
    public async Task DomainConflictIsReturnedAsNotificationWithoutChangingQuote()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "conflict");
        var customerResponse = await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Cliente", null, null, null, null, null, null));
        var customer = (await customerResponse.Content.ReadFromJsonAsync<Customer>())!;
        var created = await client.PostAsJsonAsync("/api/quotes", new QuoteRequest(customer.Id, BusinessDate.Today.AddDays(7), 0, null,
            [new QuoteItemRequest(null, "Serviço", 1, 100, 0)]));
        var quoteId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var response = await client.PostAsJsonAsync("/api/charges", new ChargeRequest(quoteId, BusinessDate.Today.AddDays(7)));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("aprovados", body.GetProperty("errors").GetProperty("")[0].GetString());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        Assert.Empty(await db.Charges.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(QuoteStatus.Draft, (await db.Quotes.IgnoreQueryFilters().SingleAsync()).Status);
    }
}
