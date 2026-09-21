using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;

public static class PublicQuoteEndpoints
{
    public static void MapPublicQuotes(this WebApplication app)
    {
        var group = app.MapGroup("/api/public/quotes").RequireRateLimiting("public");
        group.MapGet("/{token}", async (string token, IPublicQuoteService service, INotificationContext notifications, HttpContext context, CancellationToken ct) => { context.Response.Headers.CacheControl = "no-store"; return (await service.Get(token, ct)).ToHttpResult(notifications); });
        group.MapPost("/{token}/approve", async (string token, IPublicQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.Approve(token, ct)).ToHttpResult(notifications));
        group.MapPost("/{token}/reject", async (string token, IPublicQuoteService service, INotificationContext notifications, CancellationToken ct) => (await service.RejectQuote(token, ct)).ToHttpResult(notifications));
    }
}
