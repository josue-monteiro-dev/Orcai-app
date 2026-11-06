using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class PublicQuoteService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications, QuoteActivity activity, IQuoteDocumentRenderer renderer) : ServiceBase(notifications), IPublicQuoteService
{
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
            return Ok(await PublicDetail(quote, db, ct));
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
        return Ok(await PublicDetail(q, db, ct));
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
    private static async Task<object> PublicDetail(Quote q, IApplicationDbContext db, CancellationToken ct)
    {
        var customer = await db.Customers.AsNoTracking().Where(x => x.Id == q.CustomerId).Select(x => x.Name).SingleAsync(ct);
        var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
        return new
        {
            q.Number,
            CustomerName = customer,
            Business = new { business.Name, business.Document, business.Email, business.Phone, business.WhatsApp, business.LogoUrl, business.Address },
            q.IssueDate,
            q.ExpirationDate,
            Status = QuoteRules.Status(q, BusinessDate.Today),
            q.Subtotal,
            q.Discount,
            q.Total,
            q.Notes,
            q.RespondedAt,
            Items = q.Items.OrderBy(x => x.Position).Select(x => new { x.Description, x.Quantity, x.UnitPrice, x.Discount, x.Total })
        };
    }
}
