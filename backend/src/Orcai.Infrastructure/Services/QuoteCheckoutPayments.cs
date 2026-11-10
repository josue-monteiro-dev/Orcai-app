using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>
/// Applies Asaas payments of quote checkouts to the quote's charge. As with plans, nothing in the webhook is trusted:
/// the payment comes from the Asaas API and must match the charge's checkout, value and method.
/// </summary>
public sealed class QuoteCheckoutPayments(IApplicationDbContext db, ICurrentTenant tenant)
{
    /// <summary>Returns false when the charge does not exist (another product on the same Asaas account).</summary>
    public async Task<bool> Apply(Guid chargeId, AsaasPayment payment, CancellationToken ct)
    {
        var businessId = await db.Charges.IgnoreQueryFilters().Where(x => x.Id == chargeId).Select(x => (Guid?)x.BusinessId).FirstOrDefaultAsync(ct);
        if (businessId == null) return false;
        if (tenant.BusinessId != null && tenant.BusinessId != businessId) throw new UnauthorizedAccessException("Cobrança de outra empresa.");
        tenant.BusinessId = businessId;
        var charge = await db.Charges.SingleAsync(x => x.Id == chargeId, ct);

        var belongs = payment.CheckoutSession != null && payment.CheckoutSession == charge.ProviderCheckoutId
            || payment.ExternalReference == QuotePayments.Reference(charge.Id);
        if (!belongs || payment.Value != charge.Amount || payment.BillingType is not ("PIX" or "CREDIT_CARD"))
            throw new AsaasException($"A cobrança {payment.Id} não corresponde à cobrança do orçamento {charge.Id}.");
        if (charge.ProviderPaymentId != null && charge.ProviderPaymentId != payment.Id && charge.Status == ChargeStatus.Paid)
            return true; // Already paid by another attempt; a second payment is left for the business to refund in Asaas.

        var paid = !payment.Deleted && payment.Status is "CONFIRMED" or "RECEIVED" or "RECEIVED_IN_CASH";
        var wasPaid = charge.Status == ChargeStatus.Paid;
        charge.ProviderPaymentId = payment.Id;
        if (paid && !wasPaid)
        {
            charge.Status = ChargeStatus.Paid;
            charge.PaymentMethod = payment.BillingType == "PIX" ? PaymentMethod.Pix : PaymentMethod.CreditCard;
            charge.PaidAt = payment.PaymentDate is { } date ? new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).UtcDateTime : DateTime.UtcNow;
            var number = await db.Quotes.Where(x => x.Id == charge.QuoteId).Select(x => x.Number).SingleAsync(ct);
            db.AppNotifications.Add(new AppNotification
            {
                BusinessId = charge.BusinessId,
                Type = AppNotificationType.QuoteApproved,
                Title = "Pagamento recebido",
                Message = $"O orçamento {number} foi pago {(charge.PaymentMethod == PaymentMethod.Pix ? "no Pix" : "no cartão")} pelo link.",
                Link = $"/app/quotes/{charge.QuoteId}",
                DedupKey = "quote-paid:" + payment.Id
            });
        }
        else if (!paid && wasPaid && payment.Status is "REFUNDED" or "REFUND_REQUESTED" or "CHARGEBACK_REQUESTED" or "CHARGEBACK_DISPUTE" || !paid && wasPaid && payment.Deleted)
        {
            // Refunded or contested in Asaas: the charge is open again.
            charge.Status = ChargeStatus.Pending;
            charge.PaymentMethod = null;
            charge.PaidAt = null;
        }
        await db.SaveChangesAsync(ct);
        return true;
    }
}
