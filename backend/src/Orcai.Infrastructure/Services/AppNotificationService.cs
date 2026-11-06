using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class AppNotificationService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications, IConfigProvider config) : ServiceBase(notifications), IAppNotificationService
{
    public Task<ServiceResult> List(bool unreadOnly, int page, int pageSize, CancellationToken ct) => Execute(async () =>
        {
            await Sweep(ct);
            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var query = db.AppNotifications.AsNoTracking();
            if (unreadOnly) query = query.Where(x => !x.IsRead);
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(x => new { x.Id, x.Type, x.Title, x.Message, x.Link, x.IsRead, x.CreatedAt }).ToListAsync(ct);
            return Ok(new
            {
                Items = items,
                Page = page,
                PageSize = pageSize,
                TotalItems = total,
                TotalPages = (int)Math.Ceiling(total / (double)pageSize),
                Unread = await db.AppNotifications.CountAsync(x => !x.IsRead, ct)
            });
        });

    public Task<ServiceResult> UnreadCount(CancellationToken ct) => Execute(async () =>
        {
            await Sweep(ct);
            return Ok(new { Unread = await db.AppNotifications.CountAsync(x => !x.IsRead, ct) });
        });

    public Task<ServiceResult> SetRead(Guid id, NotificationReadRequest r, CancellationToken ct) => Execute(async () =>
        {
            var item = await db.AppNotifications.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item == null) return NotFound();
            item.IsRead = r.IsRead;
            await db.SaveChangesAsync(ct);
            return NoContent();
        });

    public Task<ServiceResult> ReadAll(CancellationToken ct) => Execute(async () =>
        {
            foreach (var item in await db.AppNotifications.Where(x => !x.IsRead).ToListAsync(ct)) item.IsRead = true;
            await db.SaveChangesAsync(ct);
            return NoContent();
        });

    /// <summary>
    /// Creates time-based alerts for the current business. Notifications are only visible inside the app,
    /// so generating them when the app asks is equivalent to a background job and needs no worker.
    /// </summary>
    private async Task Sweep(CancellationToken ct)
    {
        if (tenant.BusinessId is not Guid businessId) return;
        var now = DateTime.UtcNow;
        var today = BusinessDate.Today;
        var preferences = await config.Business(ct);
        var candidates = new List<AppNotification>();
        void Add(string key, AppNotificationType type, string title, string message, string link) => candidates.Add(new AppNotification
        { BusinessId = businessId, DedupKey = key, Type = type, Title = title, Message = message, Link = link });

        var overdue = await db.Charges.AsNoTracking().Where(x => x.Status == ChargeStatus.Pending && x.DueDate < today)
            .Join(db.Customers, c => c.CustomerId, u => u.Id, (c, u) => new { c.Id, c.DueDate, u.Name }).ToListAsync(ct);
        foreach (var x in overdue)
            Add($"charge:{x.Id}:overdue", AppNotificationType.ChargeOverdue, "Cobrança vencida", $"A cobrança de {x.Name} venceu em {x.DueDate:dd/MM/yyyy}.", "/app/charges");

        var limit = today.AddDays(preferences.QuoteExpiringDays);
        var expiring = await db.Quotes.AsNoTracking()
            .Where(x => (x.Status == QuoteStatus.Sent || x.Status == QuoteStatus.Viewed) && x.ExpirationDate >= today && x.ExpirationDate <= limit)
            .Join(db.Customers, q => q.CustomerId, u => u.Id, (q, u) => new { q.Id, q.Number, q.ExpirationDate, u.Name }).ToListAsync(ct);
        foreach (var x in expiring)
            Add($"quote:{x.Id}:expiring", AppNotificationType.QuoteExpiring, "Orçamento perto de expirar", $"O orçamento {x.Number} de {x.Name} vale até {x.ExpirationDate:dd/MM/yyyy} e ainda não teve resposta.", "/app/quotes/" + x.Id);

        var tasks = await db.Leads.AsNoTracking()
            .Where(x => x.NextActionStatus == LeadTaskStatus.Open && x.NextActionDueAt <= now && x.Stage != LeadStage.Won && x.Stage != LeadStage.Lost)
            .Join(db.Customers, l => l.CustomerId, u => u.Id, (l, u) => new { l.Id, l.NextAction, l.NextActionDueAt, u.Name }).ToListAsync(ct);
        foreach (var x in tasks)
            Add($"lead:{x.Id}:task:{x.NextActionDueAt!.Value.Ticks}", AppNotificationType.TaskDue, "Próxima ação vencida", $"{x.NextAction} · {x.Name}", "/app/crm?tab=tasks");

        var horizon = now.AddHours(preferences.AppointmentReminderHours);
        var appointments = await db.Appointments.AsNoTracking()
            .Where(x => x.Status == AppointmentStatus.Scheduled && x.StartsAt > now && x.StartsAt <= horizon)
            .Select(x => new { x.Id, x.Title, x.StartsAt }).ToListAsync(ct);
        foreach (var x in appointments)
        {
            var local = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.SpecifyKind(x.StartsAt, DateTimeKind.Utc), "America/Sao_Paulo");
            // The start time is part of the key: rescheduling must remind again.
            Add($"appointment:{x.Id}:{x.StartsAt.Ticks}", AppNotificationType.AppointmentSoon, "Compromisso em breve", $"{x.Title} · {local:dd/MM 'às' HH:mm}", "/app/agenda");
        }

        if (candidates.Count == 0) return;
        var keys = candidates.Select(x => x.DedupKey!).ToArray();
        var existing = await db.AppNotifications.AsNoTracking().Where(x => keys.Contains(x.DedupKey!)).Select(x => x.DedupKey!).ToListAsync(ct);
        var fresh = candidates.Where(x => !existing.Contains(x.DedupKey!)).ToArray();
        if (fresh.Length == 0) return;
        db.AppNotifications.AddRange(fresh);
        // A parallel request may have created the same alert; the unique index keeps a single copy.
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ClearTracking(); }
    }
}
