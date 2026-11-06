using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;

public static class QuoteEndpoints
{
    public static void MapQuotes(this WebApplication app)
    {
        var group = app.MapGroup("/api/quotes").RequireAuthorization();
        group.MapGet("", async (string? search, Guid? customerId, QuoteStatus? status, DateOnly? from, DateOnly? to, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.List(search, customerId, status, from, to, ct)).ToHttpResult(notifications));
        group.MapGet("/{id:guid}", async (Guid id, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Get(id, ct)).ToHttpResult(notifications));
        group.MapPost("", async (QuoteRequest r, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.CreateQuote(r, ct)).ToHttpResult(notifications));
        group.MapPut("/{id:guid}", async (Guid id, QuoteRequest r, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Update(id, r, ct)).ToHttpResult(notifications));
        group.MapDelete("/{id:guid}", async (Guid id, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Delete(id, ct)).ToHttpResult(notifications));
        group.MapPost("/{id:guid}/send", async (Guid id, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Send(id, ct)).ToHttpResult(notifications));
        group.MapPost("/{id:guid}/renew", async (Guid id, QuoteRenewRequest r, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Renew(id, r, ct)).ToHttpResult(notifications));
        group.MapPost("/{id:guid}/cancel", async (Guid id, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Cancel(id, ct)).ToHttpResult(notifications));
        group.MapPost("/{id:guid}/duplicate", async (Guid id, IQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Duplicate(id, ct)).ToHttpResult(notifications));
    }
}
