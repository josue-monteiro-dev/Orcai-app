using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;

public static class PublicQuoteEndpoints
{
    public static void MapPublicQuotes(this WebApplication app)
    {
        var group = app.MapGroup("/api/public/quotes").RequireRateLimiting("public");
        group.MapGet("/{token}", async (string token, IPublicQuoteService service, INotificationContext notifications, HttpContext context, CancellationToken ct) => { context.Response.Headers.CacheControl = "no-store"; return (await service.Get(token, ct)).ToHttpResult(notifications); });
        // Has its own limit on top of the group's. Downloading does not count as viewing or change anything.
        group.MapGet("/{token}/pdf", async (string token, IPublicQuoteService service, INotificationContext notifications, HttpContext context, CancellationToken ct) => { context.Response.Headers.CacheControl = "no-store"; return (await service.Document(token, ct)).ToHttpResult(notifications); }).RequireRateLimiting("public-document");
        group.MapPost("/{token}/approve", async (string token, IPublicQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Approve(token, ct)).ToHttpResult(notifications));
        group.MapPost("/{token}/pay", async (string token, IPublicQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Pay(token, ct)).ToHttpResult(notifications));
        group.MapPost("/{token}/reject", async (string token, IPublicQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.RejectQuote(token, ct)).ToHttpResult(notifications));
    }
}
