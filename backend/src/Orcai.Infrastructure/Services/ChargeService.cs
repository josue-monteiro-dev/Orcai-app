using Microsoft.EntityFrameworkCore;
using Npgsql;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class ChargeService(IApplicationDbContext db, INotificationContext notifications) : ServiceBase(notifications), IChargeService
{
    public Task<ServiceResult> List(CancellationToken ct) => Execute(async () =>
        {
            var rows = await db.Charges.AsNoTracking().Join(db.Customers, c => c.CustomerId, u => u.Id, (c, u) => new { Charge = c, CustomerName = u.Name })
                .Join(db.Quotes, c => c.Charge.QuoteId, q => q.Id, (c, q) => new { c.Charge, c.CustomerName, QuoteNumber = q.Number }).OrderByDescending(x => x.Charge.CreatedAt).Take(500).ToListAsync(ct);

            return Ok(rows.Select(x => new { x.Charge.Id, x.Charge.QuoteId, x.QuoteNumber, x.CustomerName, x.Charge.Amount, x.Charge.DueDate, Status = Status(x.Charge), x.Charge.PaymentMethod, x.Charge.PaidAt }));
        });

    public Task<ServiceResult> Get(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var c = await db.Charges.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);

            return c == null ? NotFound() : Ok(new { c.Id, c.QuoteId, c.CustomerId, c.Amount, c.DueDate, Status = Status(c), c.PaymentMethod, c.PaidAt });
        });

    public Task<ServiceResult> Create(ChargeRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (r.DueDate < BusinessDate.Today || r.DueDate > BusinessDate.Today.AddYears(5)) return Reject("Informe um vencimento entre hoje e os próximos cinco anos.", key: nameof(r.DueDate));

            var q = await db.Quotes.SingleOrDefaultAsync(x => x.Id == r.QuoteId, ct); if (q == null) return NotFound();
            if (await db.Charges.AnyAsync(x => x.QuoteId == q.Id, ct)) return Reject("Este orçamento já possui uma cobrança.", NotificationKind.Conflict);
            var c = QuoteRules.CreateCharge(q, r.DueDate); db.Charges.Add(c);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return Reject("Este orçamento já possui uma cobrança.", NotificationKind.Conflict); }
            return Created("/api/charges/" + c.Id, new { c.Id, c.Amount, c.DueDate, c.Status });
        });

    public Task<ServiceResult> MarkPaid(Guid id, PaymentRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!Enum.IsDefined(r.PaymentMethod)) return Reject("Forma de pagamento inválida.", key: nameof(r.PaymentMethod));

            var c = await db.Charges.SingleOrDefaultAsync(x => x.Id == id, ct); if (c == null) return NotFound();
            QuoteRules.MarkPaid(c, r.PaymentMethod); await db.SaveChangesAsync(ct); return Ok(new { c.Id, c.Status, c.PaymentMethod, c.PaidAt });
        });

    public static ChargeStatus Status(Charge c) => c.Status == ChargeStatus.Pending && c.DueDate < BusinessDate.Today ? ChargeStatus.Overdue : c.Status;
}
