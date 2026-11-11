using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class DashboardService(IApplicationDbContext db, INotificationContext notifications) : ServiceBase(notifications), IDashboardService
{
    public Task<ServiceResult> Summary(CancellationToken ct) => Execute(async () =>
        {
            var today = BusinessDate.Today; var start = new DateOnly(today.Year, today.Month, 1);
            var end = start.AddMonths(1);
            var quotes = await db.Quotes.AsNoTracking().Where(x => x.IssueDate >= start && x.IssueDate < end && x.Status != QuoteStatus.Cancelled).ToListAsync(ct);
            // Only open charges and this month's payments matter here; old paid ones would grow this read forever. One extra day covers the time zone.
            var paidFrom = start.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var charges = await db.Charges.AsNoTracking().Where(x => x.Status == ChargeStatus.Pending || x.Status == ChargeStatus.Overdue || (x.Status == ChargeStatus.Paid && x.PaidAt >= paidFrom)).ToListAsync(ct);
            var recent = await db.Quotes.AsNoTracking().Join(db.Customers, q => q.CustomerId, c => c.Id, (q, c) => new { Quote = q, CustomerName = c.Name }).OrderByDescending(x => x.Quote.CreatedAt).Take(5).ToListAsync(ct);
            var monthStartUtc = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(start.ToDateTime(TimeOnly.MinValue), "America/Sao_Paulo", "UTC");
            var customers = await db.Customers.CountAsync(ct);
            var newCustomers = await db.Customers.CountAsync(x => x.CreatedAt >= monthStartUtc, ct);
            var approved = quotes.Where(x => x.Status == QuoteStatus.Approved).ToArray();
            var received = charges.Where(x => x.Status == ChargeStatus.Paid && x.PaidAt.HasValue && DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(x.PaidAt.Value, "America/Sao_Paulo")) >= start && DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(x.PaidAt.Value, "America/Sao_Paulo")) < end).Sum(x => x.Amount);
            return Ok(new
            {
                Month = start,
                TotalQuoted = quotes.Sum(x => x.Total),
                ApprovedAmount = approved.Sum(x => x.Total),
                PendingAmount = quotes.Where(x => QuoteRules.Status(x, today) is QuoteStatus.Sent or QuoteStatus.Viewed).Sum(x => x.Total),
                ReceivedAmount = received,
                NumberOfQuotes = quotes.Count,
                Customers = customers,
                NewCustomers = newCustomers,
                ApprovalRate = quotes.Count == 0 ? 0 : decimal.Round(100m * approved.Length / quotes.Count, 1),
                PendingCharges = charges.Where(x => x.Status is ChargeStatus.Pending or ChargeStatus.Overdue).OrderBy(x => x.DueDate).Take(5).Select(x => new { x.Id, x.QuoteId, x.Amount, x.DueDate, Status = ChargeService.Status(x) }),
                RecentQuotes = recent.Select(x => new { x.Quote.Id, x.Quote.Number, x.CustomerName, x.Quote.Total, Status = QuoteRules.Status(x.Quote, today) })

            });
        });

}
