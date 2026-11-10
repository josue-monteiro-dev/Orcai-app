using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class QuoteService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications, IValidator<QuoteRequest> quoteValidator, QuoteActivity activity, IConfigProvider config) : ServiceBase(notifications), IQuoteService
{
    public Task<ServiceResult> List(string? search, Guid? customerId, QuoteStatus? status, DateOnly? from, DateOnly? to, CancellationToken ct) => Execute(async () =>
        {
            var today = BusinessDate.Today;
            var query = db.Quotes.AsNoTracking();

            if (customerId != null) query = query.Where(x => x.CustomerId == customerId);
            if (from != null) query = query.Where(x => x.IssueDate >= from);
            if (to != null) query = query.Where(x => x.IssueDate <= to);
            if (status == QuoteStatus.Expired) query = query.Where(x => x.Status == QuoteStatus.Expired || (x.Status == QuoteStatus.Sent || x.Status == QuoteStatus.Viewed) && x.ExpirationDate < today);
            else if (status != null) { query = query.Where(x => x.Status == status); if (status is QuoteStatus.Sent or QuoteStatus.Viewed) query = query.Where(x => x.ExpirationDate >= today); }
            var joined = query.Join(db.Customers, q => q.CustomerId, c => c.Id, (q, c) => new { Quote = q, Customer = c.Name });
            if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); joined = joined.Where(x => x.Quote.Number.ToLower().Contains(term) || x.Customer.ToLower().Contains(term)); }
            var rows = await joined.OrderByDescending(x => x.Quote.CreatedAt).Take(500).ToListAsync(ct);
            return Ok(rows.Select(x => new { x.Quote.Id, x.Quote.Number, x.Quote.CustomerId, CustomerName = x.Customer, x.Quote.IssueDate, x.Quote.ExpirationDate, x.Quote.Total, Status = QuoteRules.Status(x.Quote, today) }));
        });

    public Task<ServiceResult> Get(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var q = await db.Quotes.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct);

            return q == null ? NotFound() : Ok(await Detail(q, db, ct));
        });

    public Task<ServiceResult> CreateQuote(QuoteRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(quoteValidator, r, ct)) return Invalid();
            var error = await CheckReferences(r, db, ct); if (error != null) return error;
            return await Create(r, db, tenant, ct);
        });

    public Task<ServiceResult> Update(Guid id, QuoteRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(quoteValidator, r, ct)) return Invalid();
            var q = await db.Quotes.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct);
            if (q == null) return NotFound();
            if (q.Status != QuoteStatus.Draft) return Reject("Apenas rascunhos podem ser editados. Duplique para fazer uma nova proposta.", NotificationKind.Conflict);
            var error = await CheckReferences(r, db, ct); if (error != null) return error;
            var oldItems = q.Items.ToArray();
            Apply(r, q);
            db.QuoteItems.RemoveRange(oldItems);
            db.QuoteItems.AddRange(q.Items);
            await db.SaveChangesAsync(ct);
            return Ok(await Detail(q, db, ct));
        });

    public Task<ServiceResult> Delete(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var q = await db.Quotes.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct);

            if (q == null) return NotFound();
            if (q.Status != QuoteStatus.Draft) return Reject("Apenas rascunhos podem ser excluídos.", NotificationKind.Conflict);
            db.Quotes.Remove(q); await db.SaveChangesAsync(ct); return NoContent();
        });

    public Task<ServiceResult> Send(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var q = await db.Quotes.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (q == null) return NotFound();
            var firstSend = q.Status == QuoteStatus.Draft;
            QuoteRules.Send(q, BusinessDate.Today);
            if (firstSend) await activity.OnSent(q, ct);
            await db.SaveChangesAsync(ct);
            return Ok(new { q.PublicToken, Status = QuoteRules.Status(q, BusinessDate.Today) });
        });

    public Task<ServiceResult> Renew(Guid id, QuoteRenewRequest r, CancellationToken ct) => Execute(async () =>
        {
            var q = await db.Quotes.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct);
            if (q == null) return NotFound();
            QuoteRules.Renew(q, r.ExpirationDate, BusinessDate.Today);
            activity.OnRenewed(q);
            await db.SaveChangesAsync(ct);
            return Ok(await Detail(q, db, ct));
        });

    public Task<ServiceResult> Cancel(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var q = await db.Quotes.Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct);
            if (q == null) return NotFound();
            QuoteRules.Cancel(q);
            await activity.OnCancelled(q, ct);
            await db.SaveChangesAsync(ct);
            return Ok(await Detail(q, db, ct));
        });

    public Task<ServiceResult> Duplicate(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var q = await db.Quotes.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct);
            if (q == null) return NotFound();
            // The copy keeps its link to the catalog, except for items no longer sold.
            var linked = q.Items.Where(x => x.ProductServiceId != null).Select(x => x.ProductServiceId!.Value).Distinct().ToArray();
            var active = (await db.Products.AsNoTracking().Where(x => linked.Contains(x.Id) && x.Active).Select(x => x.Id).ToListAsync(ct)).ToHashSet();
            var r = new QuoteRequest(q.CustomerId, BusinessDate.Today.AddDays((await config.Business(ct)).DefaultQuoteValidityDays), q.Discount, q.Notes,
                q.Items.OrderBy(x => x.Position).Select(x => new QuoteItemRequest(x.ProductServiceId is Guid product && active.Contains(product) ? product : null, x.Description, x.Quantity, x.UnitPrice, x.Discount)).ToList());
            return await Create(r, db, tenant, ct);
        });

    private async Task<ServiceResult?> CheckReferences(QuoteRequest r, IApplicationDbContext db, CancellationToken ct)
    {
        if (!await db.Customers.AnyAsync(x => x.Id == r.CustomerId, ct))
            notifications.Add(nameof(r.CustomerId), "Selecione um cliente da sua empresa.");
        var ids = r.Items.Where(x => x.ProductServiceId != null).Select(x => x.ProductServiceId!.Value).Distinct().ToArray();
        if (await db.Products.CountAsync(x => ids.Contains(x.Id) && x.Active, ct) != ids.Length)
            notifications.Add(nameof(r.Items), "Produto/serviço inválido ou inativo.");
        return notifications.HasNotifications ? Invalid() : null;
    }
    private static void Apply(QuoteRequest r, Quote q)
    {
        q.CustomerId = r.CustomerId; q.ExpirationDate = r.ExpirationDate; q.Discount = r.Discount; q.Notes = r.Notes; q.UpdatedAt = DateTime.UtcNow;
        q.Items = r.Items.Select((x, position) => new QuoteItem
        {
            BusinessId = q.BusinessId,
            QuoteId = q.Id,
            Position = position,
            ProductServiceId = x.ProductServiceId,
            Description = x.Description.Trim(),
            Quantity = x.Quantity,
            UnitPrice = x.UnitPrice,
            Discount = x.Discount
        }).ToList();
        QuoteRules.Calculate(q);
    }
    private async Task<ServiceResult> Create(QuoteRequest r, IApplicationDbContext db, ICurrentTenant tenant, CancellationToken ct)
    {
        if (tenant.BusinessId is null) return Forbid();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var business = await db.Businesses.SingleAsync(ct);
            var quote = new Quote { BusinessId = business.Id, Number = "ORC-" + business.NextQuoteNumber.ToString("D6"), IssueDate = BusinessDate.Today };
            business.NextQuoteNumber++;
            Apply(r, quote); db.Quotes.Add(quote);
            try { await db.SaveChangesAsync(ct); return Created("/api/quotes/" + quote.Id, await Detail(quote, db, ct)); }
            catch (DbUpdateConcurrencyException) { db.ClearTracking(); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Quotes_BusinessId_Number" }) { db.ClearTracking(); }
        }
        return Reject("Outra criação ocorreu ao mesmo tempo. Tente novamente.", NotificationKind.Conflict);
    }
    public static async Task<object> Detail(Quote q, IApplicationDbContext db, CancellationToken ct)
    {
        var customer = await db.Customers.AsNoTracking().SingleAsync(x => x.Id == q.CustomerId, ct);
        var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
        return new
        {
            q.Id,
            q.Number,
            q.CustomerId,
            CustomerName = customer.Name,
            Customer = customer,
            Business = new { business.Name, business.Document, business.Email, business.Phone, business.WhatsApp, LogoUrl = business.PublicLogoUrl, business.Address },
            q.IssueDate,
            q.ExpirationDate,
            Status = QuoteRules.Status(q, BusinessDate.Today),
            q.Subtotal,
            q.Discount,
            q.Total,
            q.Notes,
            q.PublicToken,
            q.RespondedAt,
            Items = q.Items.OrderBy(x => x.Position).Select(x => new { x.Id, x.ProductServiceId, x.Description, x.Quantity, x.UnitPrice, x.Discount, x.Total })
        };
    }
}
