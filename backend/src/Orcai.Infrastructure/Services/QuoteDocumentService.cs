using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class QuoteDocumentService(IApplicationDbContext db, INotificationContext notifications, IQuoteDocumentRenderer renderer) : ServiceBase(notifications), IQuoteDocumentService
{
    public Task<ServiceResult> Get(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var q = await db.Quotes.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == id, ct);

            if (q == null) return NotFound();
            var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
            var customer = await db.Customers.AsNoTracking().SingleAsync(x => x.Id == q.CustomerId, ct);
            var content = await renderer.Render(q, business, customer, ct);
            return Ok(new DocumentResponse(content, "application/pdf", q.Number + ".pdf"));
        });

}
