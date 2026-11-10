using System.Text.Json;
using Orcai.Api.Utils;
using Orcai.Application;
namespace Orcai.Api;

public static class BillingEndpoints
{
    private const int MaxWebhookBytes = 65_536;

    public static void MapBilling(this WebApplication app)
    {
        var billing = app.MapGroup("/api/billing").RequireAuthorization();
        billing.MapGet("", async (IBillingService service, INotificationContext notifications, CancellationToken ct) => (await service.Overview(ct)).ToHttpResult(notifications));
        billing.MapPost("/checkout", async (StartCheckoutRequest r, IBillingService service, INotificationContext notifications, CancellationToken ct) => (await service.Start(r, ct)).ToHttpResult(notifications));
        billing.MapPost("/sync", async (IBillingService service, INotificationContext notifications, CancellationToken ct) => (await service.Sync(ct)).ToHttpResult(notifications));
        billing.MapPost("/cancel", async (IBillingService service, INotificationContext notifications, CancellationToken ct) => (await service.CancelSubscription(ct)).ToHttpResult(notifications));
        var payments = app.MapGroup("/api/payments/account").RequireAuthorization();
        payments.MapGet("", async (IPaymentAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.Get(ct)).ToHttpResult(notifications));
        payments.MapPost("", async (PaymentAccountRequest r, IPaymentAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.Create(r, ct)).ToHttpResult(notifications));
        app.MapGet("/api/referral", async (Orcai.Infrastructure.Services.IReferralService service, INotificationContext notifications, CancellationToken ct) => (await service.Overview(ct)).ToHttpResult(notifications)).RequireAuthorization();
        billing.MapPost("/withdraw", async (IBillingService service, INotificationContext notifications, CancellationToken ct) => (await service.Withdraw(ct)).ToHttpResult(notifications));

        // Configure this URL as a webhook in the Asaas account, with the same Asaas:WebhookToken as its access token.
        app.MapPost("/api/webhooks/asaas", async (HttpRequest request, IAsaasClient asaas, IBillingService service, ILoggerFactory loggers, CancellationToken ct) =>
        {
            if (!asaas.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (!asaas.VerifyWebhook(request.Headers["asaas-access-token"].ToString())) return Results.Unauthorized();
            if (request.ContentLength > MaxWebhookBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            JsonDocument document;
            try { document = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct); }
            catch (JsonException) { return Results.BadRequest(); }
            using (document)
            {
                try
                {
                    await service.ProcessWebhook(document.RootElement, ct);
                }
                catch (AsaasException exception)
                {
                    // Not acknowledged: Asaas retries, and the payment is read again from its API.
                    loggers.CreateLogger("AsaasWebhook").LogError(exception, "Asaas webhook could not be applied.");
                    return Results.StatusCode(StatusCodes.Status502BadGateway);
                }
            }
            return Results.Ok();
        });
    }
}
