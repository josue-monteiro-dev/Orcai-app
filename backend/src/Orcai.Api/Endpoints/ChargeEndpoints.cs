using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;

public static class ChargeEndpoints
{
    public static void MapCharges(this WebApplication app)
    {
        var group = app.MapGroup("/api/charges").RequireAuthorization();
        group.MapGet("", async (IChargeService service, INotificationContext notifications, CancellationToken ct) => (await service.List(ct)).ToHttpResult(notifications));
        group.MapGet("/{id:guid}", async (Guid id, IChargeService service, INotificationContext notifications, CancellationToken ct) => (await service.Get(id, ct)).ToHttpResult(notifications));
        group.MapPost("", async (ChargeRequest r, IChargeService service, INotificationContext notifications, CancellationToken ct) => (await service.Create(r, ct)).ToHttpResult(notifications));
        group.MapPost("/{id:guid}/mark-paid", async (Guid id, PaymentRequest r, IChargeService service, INotificationContext notifications, CancellationToken ct) => (await service.MarkPaid(id, r, ct)).ToHttpResult(notifications));
    }
}
