using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class PublicQuoteService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications, QuoteActivity activity, IQuoteDocumentRenderer renderer,
    IAsaasClient asaas, IConfigProvider config, IIntegrationSettings settings, ILogger<PublicQuoteService> logger) : ServiceBase(notifications), IPublicQuoteService
{
    /// <summary>Opens (or reuses) the Asaas checkout for an approved quote. The amount is the quote's open charge.</summary>
    public Task<ServiceResult> Pay(string token, CancellationToken ct) => Execute(async () =>
        {
            if (!asaas.QuotePaymentsEnabled) return NotFound();
            var quote = await Find(token, db, tenant, ct);
            if (quote == null) return NotFound();
            if (!QuotePayments.CanPay(QuoteRules.Status(quote, BusinessDate.Today), quote.Total))
                return Reject("Este orçamento não pode ser pago online.", NotificationKind.Conflict);
            var account = await db.PaymentAccounts.AsNoTracking().SingleOrDefaultAsync(ct);
            if (account?.Status != PaymentAccountStatus.Approved) return Reject("Esta empresa ainda não recebe pagamentos pelo link.", NotificationKind.Conflict);
            var charge = await db.Charges.Where(x => x.QuoteId == quote.Id && x.Status != ChargeStatus.Cancelled).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (charge?.Status == ChargeStatus.Paid) return Reject("Este orçamento já foi pago.", NotificationKind.Conflict);
            if (charge == null)
            {
                charge = new Charge { BusinessId = quote.BusinessId, QuoteId = quote.Id, CustomerId = quote.CustomerId, Amount = quote.Total, DueDate = BusinessDate.Today.AddDays(3) };
                db.Charges.Add(charge);
            }
            if (charge.Amount < BillingRules.MinimumAmount) return Reject("Este valor não pode ser pago online.", NotificationKind.Conflict);
            var now = DateTime.UtcNow;
            if (charge.CheckoutUrl != null && charge.CheckoutCreatedAt > now.AddMinutes(-50)) return Ok(new { Url = charge.CheckoutUrl });

            var business = await db.Businesses.AsNoTracking().Select(x => x.Name).SingleAsync(ct);
            var fee = (await config.Platform(ct)).PaymentFeePercent;
            try
            {
                var session = await asaas.CreateQuoteCheckout(new QuoteCheckoutRequest(charge.Id, quote.Number, business, charge.Amount, account.WalletId,
                    QuotePayments.BusinessShare(fee), $"{settings.PublicBaseUrl}/q/{token}"), ct);
                charge.ProviderCheckoutId = session.Id;
                charge.CheckoutUrl = session.Url;
                charge.CheckoutCreatedAt = now;
            }
            catch (AsaasException exception)
            {
                logger.LogWarning(exception, "Quote checkout for quote {QuoteId} could not be created.", quote.Id);
                return Reject("Não foi possível abrir o pagamento agora. Tente de novo em alguns minutos.", NotificationKind.Conflict);
            }
            await db.SaveChangesAsync(ct);
            return Ok(new { Url = charge.CheckoutUrl });
        });

    public Task<ServiceResult> Get(string token, CancellationToken ct) => Execute(async () =>
        {

            var quote = await Find(token, db, tenant, ct);
            if (quote == null) return NotFound();
            if (quote.Status == QuoteStatus.Sent && QuoteRules.Status(quote, BusinessDate.Today) != QuoteStatus.Expired)
            {
                quote.Status = QuoteStatus.Viewed; quote.UpdatedAt = DateTime.UtcNow;
                await activity.OnViewed(quote, ct);
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException) { db.ClearTracking(); quote = (await Find(token, db, tenant, ct))!; }
            }
            return Ok(await Detail(quote, ct));
        });

    public Task<ServiceResult> Approve(string token, CancellationToken ct) => Execute(async () =>
        { return await Decide(token, true, db, tenant, ct); });

    public Task<ServiceResult> RejectQuote(string token, CancellationToken ct) => Execute(async () =>
        { return await Decide(token, false, db, tenant, ct); });

    /// <summary>Whoever holds the link sees what the public page shows: the customer's contact data stays out of the file too.</summary>
    public Task<ServiceResult> Document(string token, CancellationToken ct) => Execute(async () =>
        {
            var quote = await Find(token, db, tenant, ct);
            if (quote == null) return NotFound();
            var customer = await db.Customers.AsNoTracking().Where(x => x.Id == quote.CustomerId).Select(x => x.Name).SingleAsync(ct);
            var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
            var content = await renderer.Render(quote, business, new Customer { Name = customer }, ct);
            return Ok(new DocumentResponse(content, "application/pdf", quote.Number + ".pdf"));
        });

    private async Task<ServiceResult> Decide(string token, bool approve, IApplicationDbContext db, ICurrentTenant tenant, CancellationToken ct)
    {
        var q = await Find(token, db, tenant, ct); if (q == null) return NotFound();
        QuoteRules.Decide(q, approve, BusinessDate.Today);
        await activity.OnDecided(q, approve, ct);
        await db.SaveChangesAsync(ct);
        return Ok(await Detail(q, ct));
    }

    /// <summary>The public view plus whether the customer can pay online now, and whether it is paid.</summary>
    private async Task<object> Detail(Quote q, CancellationToken ct)
    {
        var paid = await db.Charges.AnyAsync(x => x.QuoteId == q.Id && x.Status == ChargeStatus.Paid, ct);
        var canPay = !paid && asaas.QuotePaymentsEnabled && QuotePayments.CanPay(QuoteRules.Status(q, BusinessDate.Today), q.Total)
            && await db.PaymentAccounts.AnyAsync(x => x.Status == PaymentAccountStatus.Approved, ct);
        return await PublicDetail(q, db, canPay, paid, ct);
    }
    // Only this capability lookup bypasses tenant filters. No tenant ID is accepted from the caller.
    private static async Task<Quote?> Find(string token, IApplicationDbContext db, ICurrentTenant tenant, CancellationToken ct)
    {
        if (!Regex.IsMatch(token, "^[a-f0-9]{64}$")) return null;
        var locator = await db.Quotes.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.PublicToken == token && x.Status != QuoteStatus.Draft)
            .Select(x => new { x.Id, x.BusinessId }).SingleOrDefaultAsync(ct);
        if (locator == null) return null;
        tenant.BusinessId = locator.BusinessId;
        return await db.Quotes.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == locator.Id && x.Status != QuoteStatus.Draft, ct);
    }
    private static async Task<object> PublicDetail(Quote q, IApplicationDbContext db, bool canPay, bool paid, CancellationToken ct)
    {
        var customer = await db.Customers.AsNoTracking().Where(x => x.Id == q.CustomerId).Select(x => x.Name).SingleAsync(ct);
        var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
        return new
        {
            q.Number,
            CustomerName = customer,
            Business = new { business.Name, business.Document, business.Email, business.Phone, business.WhatsApp, LogoUrl = business.PublicLogoUrl, business.Address, business.ReferralCode },
            q.IssueDate,
            q.ExpirationDate,
            Status = QuoteRules.Status(q, BusinessDate.Today),
            q.Subtotal,
            q.Discount,
            q.Total,
            q.Notes,
            q.Title,
            q.DeliveryDays,
            q.Shipping,
            q.Terms,
            q.HideItemPrices,
            q.RespondedAt,
            CanPay = canPay,
            Paid = paid,
            // With prices hidden, the customer's browser never receives the value of each item.
            Items = q.Items.OrderBy(x => x.Position).Select(x => new { x.Description, x.Quantity, UnitPrice = q.HideItemPrices ? 0 : x.UnitPrice, Discount = q.HideItemPrices ? 0 : x.Discount, Total = q.HideItemPrices ? 0 : x.Total })
        };
    }
}
