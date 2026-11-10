using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class CrmService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications, IValidator<LeadRequest> leadValidator, IValidator<LeadTaskRequest> taskValidator, IConfigProvider config) : ServiceBase(notifications), ICrmService
{
    public Task<ServiceResult> ListLeads(string? search, LeadStage? stage, CancellationToken ct) => Execute(async () =>
        {
            var query = db.Leads.AsNoTracking().Join(db.Customers, l => l.CustomerId, c => c.Id, (l, c) => new { Lead = l, Customer = c.Name, c.Phone, c.WhatsApp });
            if (stage != null) query = query.Where(x => x.Lead.Stage == stage);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(x => x.Customer.ToLower().Contains(term) || x.Lead.Title.ToLower().Contains(term));
            }
            var rows = await query.OrderByDescending(x => x.Lead.UpdatedAt).Take(500).ToListAsync(ct);
            var engaged = await Engagement(rows.Select(x => x.Lead), ct);
            var staleHours = (await config.Business(ct)).LeadStaleHours;
            return Ok(rows.Select(x => ToResponse(new LeadRow(x.Lead, x.Customer, x.Phone, x.WhatsApp), engaged, staleHours)));
        });

    public Task<ServiceResult> Summary(CancellationToken ct) => Execute(async () =>
        {
            var leads = await db.Leads.AsNoTracking().ToListAsync(ct);
            var engaged = await Engagement(leads, ct);
            var now = DateTime.UtcNow;
            var staleHours = (await config.Business(ct)).LeadStaleHours;
            var open = leads.Where(x => LeadRules.IsOpen(x.Stage)).ToArray();
            var won = leads.Count(x => x.Stage == LeadStage.Won);
            var lost = leads.Count(x => x.Stage == LeadStage.Lost);
            return Ok(new
            {
                StageCounts = Enum.GetValues<LeadStage>().ToDictionary(s => s.ToString(), s => leads.Count(x => x.Stage == s)),
                Total = leads.Count,
                OpenValue = open.Sum(x => x.EstimatedValue ?? 0),
                WonValue = leads.Where(x => x.Stage == LeadStage.Won).Sum(x => x.EstimatedValue ?? 0),
                WinRate = won + lost == 0 ? 0 : decimal.Round(100m * won / (won + lost), 1),
                WithoutNextAction = open.Count(x => IsStale(x, now, staleHours)),
                OverdueActions = open.Count(x => IsOverdue(x, now)),
                HotLeads = open.Count(x => Score(x, engaged) >= LeadRules.HotThreshold)
            });
        });

    public Task<ServiceResult> CreateLead(LeadRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(leadValidator, r, ct)) return Invalid();
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            if (!await db.Customers.AnyAsync(x => x.Id == r.CustomerId, ct)) return Reject("Selecione um cliente da sua empresa.", key: nameof(r.CustomerId));
            var lead = new Lead { BusinessId = businessId };
            Apply(r, lead);
            if (!string.IsNullOrWhiteSpace(r.NextAction))
                LeadRules.ApplyTask(lead, r.NextAction, r.NextActionDueAt?.UtcDateTime, LeadTaskStatus.Open, DateTime.UtcNow);
            db.Leads.Add(lead);
            await db.SaveChangesAsync(ct);
            return Created("/api/crm/leads/" + lead.Id, await Detail(lead, ct));
        });

    public Task<ServiceResult> UpdateLead(Guid id, LeadRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(leadValidator, r, ct)) return Invalid();
            var lead = await db.Leads.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (lead == null) return NotFound();
            if (!await db.Customers.AnyAsync(x => x.Id == r.CustomerId, ct)) return Reject("Selecione um cliente da sua empresa.", key: nameof(r.CustomerId));
            if (lead.QuoteId != null && lead.CustomerId != r.CustomerId) return Reject("Esta oportunidade tem orçamento enviado; o cliente não pode ser trocado.", NotificationKind.Conflict);
            Apply(r, lead);
            await db.SaveChangesAsync(ct);
            return Ok(await Detail(lead, ct));
        });

    public Task<ServiceResult> ChangeStage(Guid id, LeadStageRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!Enum.IsDefined(r.Stage)) return Reject("Etapa inválida.", key: nameof(r.Stage));
            if (r.LostReason?.Length > 240) return Reject("Use no máximo 240 caracteres no motivo.", key: nameof(r.LostReason));
            var lead = await db.Leads.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (lead == null) return NotFound();
            lead.Stage = r.Stage;
            lead.LostReason = r.Stage == LeadStage.Lost ? r.LostReason?.Trim() : null;
            lead.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Ok(await Detail(lead, ct));
        });

    public Task<ServiceResult> UpdateTask(Guid id, LeadTaskRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(taskValidator, r, ct)) return Invalid();
            var lead = await db.Leads.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (lead == null) return NotFound();
            var history = LeadRules.ApplyTask(lead, r.NextAction, r.DueAt?.UtcDateTime, r.Status, DateTime.UtcNow);
            if (history != null) db.LeadTaskHistory.Add(history);
            await db.SaveChangesAsync(ct);
            return Ok(await Detail(lead, ct));
        });

    public Task<ServiceResult> TaskHistory(Guid id, CancellationToken ct) => Execute(async () =>
        {
            if (!await db.Leads.AnyAsync(x => x.Id == id, ct)) return NotFound();
            var rows = await db.LeadTaskHistory.AsNoTracking().Where(x => x.LeadId == id).OrderByDescending(x => x.OccurredAt).ToListAsync(ct);
            return Ok(rows.Select(x => new { x.Id, x.Description, x.DueAt, x.Outcome, x.OccurredAt }));
        });

    public Task<ServiceResult> DeleteLead(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var lead = await db.Leads.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (lead == null) return NotFound();
            db.Leads.Remove(lead);
            await db.SaveChangesAsync(ct);
            return NoContent();
        });

    public Task<ServiceResult> Customers(string? search, CancellationToken ct) => Execute(async () =>
        {
            var query = db.Customers.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(x => x.Name.ToLower().Contains(term));
            }
            var customers = await query.OrderBy(x => x.Name).Take(500).ToListAsync(ct);
            var ids = customers.Select(x => x.Id).ToArray();
            var leads = await db.Leads.AsNoTracking().Where(x => ids.Contains(x.CustomerId)).ToListAsync(ct);
            var engaged = await Engagement(leads, ct);
            var quotes = await db.Quotes.AsNoTracking().Where(x => ids.Contains(x.CustomerId)).Select(x => new { x.CustomerId, x.Status, x.Total, x.CreatedAt }).ToListAsync(ct);
            var paid = await db.Charges.AsNoTracking().Where(x => ids.Contains(x.CustomerId) && x.Status == ChargeStatus.Paid).Select(x => new { x.CustomerId, x.Amount }).ToListAsync(ct);
            var contacts = await db.ConversationMessages.AsNoTracking().Where(x => ids.Contains(x.CustomerId)).GroupBy(x => x.CustomerId).Select(g => new { g.Key, At = g.Max(x => x.OccurredAt) }).ToDictionaryAsync(x => x.Key, x => x.At, ct);
            return Ok(customers.Select(c =>
            {
                var own = leads.Where(x => x.CustomerId == c.Id).ToArray();
                var current = own.Where(x => LeadRules.IsOpen(x.Stage)).OrderByDescending(x => x.UpdatedAt).FirstOrDefault() ?? own.OrderByDescending(x => x.UpdatedAt).FirstOrDefault();
                var ownQuotes = quotes.Where(x => x.CustomerId == c.Id).ToArray();
                return new
                {
                    c.Id,
                    c.Name,
                    c.Phone,
                    c.WhatsApp,
                    c.Email,
                    c.CreatedAt,
                    Stage = current?.Stage,
                    Score = current == null ? (int?)null : Score(current, engaged),
                    IsHot = current != null && Score(current, engaged) >= LeadRules.HotThreshold,
                    QuoteCount = ownQuotes.Length,
                    ApprovedTotal = ownQuotes.Where(x => x.Status == QuoteStatus.Approved).Sum(x => x.Total),
                    ReceivedTotal = paid.Where(x => x.CustomerId == c.Id).Sum(x => x.Amount),
                    LastQuoteAt = ownQuotes.Length == 0 ? (DateTime?)null : ownQuotes.Max(x => x.CreatedAt),
                    LastContactAt = contacts.TryGetValue(c.Id, out var at) ? at : (DateTime?)null
                };
            }));
        });

    /// <summary>Customers worth a human follow-up, judged by their latest quote. Nothing is sent from here.</summary>
    public Task<ServiceResult> Reactivation(string? category, CancellationToken ct) => Execute(async () =>
        {
            if (category is not (null or "" or "no_response" or "lost" or "return_due")) return Reject("Categoria de reativação inválida.", key: nameof(category));
            var now = DateTime.UtcNow;
            var today = BusinessDate.Today;
            var preferences = await config.Business(ct);
            var handled = await db.Leads.AsNoTracking()
                .Where(x => x.Stage != LeadStage.Won && x.Stage != LeadStage.Lost && x.NextActionStatus == LeadTaskStatus.Open)
                .Select(x => x.CustomerId).ToListAsync(ct);
            var booked = await db.Appointments.AsNoTracking()
                .Where(x => x.Status == AppointmentStatus.Scheduled && x.StartsAt > now && x.CustomerId != null)
                .Select(x => x.CustomerId!.Value).ToListAsync(ct);
            var skip = handled.Concat(booked).ToHashSet();
            var quotes = await db.Quotes.AsNoTracking().ToListAsync(ct);
            var customers = await db.Customers.AsNoTracking().ToDictionaryAsync(x => x.Id, ct);
            var candidates = quotes.GroupBy(x => x.CustomerId)
                .Where(g => !skip.Contains(g.Key) && customers.ContainsKey(g.Key))
                .Select(g =>
                {
                    var latest = g.OrderByDescending(x => x.CreatedAt).First();
                    var (segment, at) = Classify(latest, now, today, preferences);
                    var customer = customers[g.Key];
                    return new { CustomerId = g.Key, CustomerName = customer.Name, customer.Phone, customer.WhatsApp, Category = segment, QuoteId = latest.Id, QuoteNumber = latest.Number, latest.Total, LastActivityAt = at };
                })
                .Where(x => x.Category != null && (string.IsNullOrEmpty(category) || x.Category == category))
                .OrderByDescending(x => x.LastActivityAt)
                .Take(500);
            return Ok(candidates.ToArray());
        });

    private static (string? Category, DateTime At) Classify(Quote quote, DateTime now, DateOnly today, BusinessSettings preferences)
    {
        var status = QuoteRules.Status(quote, today);
        if (status is QuoteStatus.Sent or QuoteStatus.Viewed)
            return quote.UpdatedAt <= now.AddDays(-preferences.ReactivationNoResponseDays) ? ("no_response", quote.UpdatedAt) : (null, quote.UpdatedAt);
        if (status is QuoteStatus.Rejected or QuoteStatus.Expired)
        {
            var at = quote.RespondedAt ?? quote.ExpirationDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            return at >= now.AddDays(-preferences.ReactivationLostWindowDays) ? ("lost", at) : (null, at);
        }
        if (status == QuoteStatus.Approved)
        {
            var at = quote.RespondedAt ?? quote.UpdatedAt;
            return at <= now.AddDays(-preferences.ReactivationReturnDays) ? ("return_due", at) : (null, at);
        }
        return (null, quote.UpdatedAt);
    }

    private static void Apply(LeadRequest r, Lead lead)
    {
        lead.CustomerId = r.CustomerId;
        lead.Title = r.Title.Trim();
        lead.Stage = r.Stage;
        lead.EstimatedValue = r.EstimatedValue;
        lead.Source = string.IsNullOrWhiteSpace(r.Source) ? null : r.Source.Trim();
        lead.Notes = r.Notes;
        if (r.Stage != LeadStage.Lost) lead.LostReason = null;
        lead.UpdatedAt = DateTime.UtcNow;
    }

    private sealed record LeadRow(Lead Lead, string Customer, string? Phone, string? WhatsApp);

    /// <summary>Ids of leads whose quote was viewed or whose customer has an upcoming appointment.</summary>
    private async Task<HashSet<Guid>> Engagement(IEnumerable<Lead> leads, CancellationToken ct)
    {
        var list = leads.ToArray();
        var quoteIds = list.Where(x => x.QuoteId != null).Select(x => x.QuoteId!.Value).ToArray();
        var customerIds = list.Select(x => x.CustomerId).Distinct().ToArray();
        var now = DateTime.UtcNow;
        var viewed = await db.Quotes.AsNoTracking().Where(x => quoteIds.Contains(x.Id) && x.Status == QuoteStatus.Viewed).Select(x => x.Id).ToListAsync(ct);
        var booked = await db.Appointments.AsNoTracking()
            .Where(x => x.CustomerId != null && customerIds.Contains(x.CustomerId.Value) && x.Status == AppointmentStatus.Scheduled && x.StartsAt > now)
            .Select(x => x.CustomerId!.Value).ToListAsync(ct);
        return list.Where(x => (x.QuoteId != null && viewed.Contains(x.QuoteId.Value)) || booked.Contains(x.CustomerId)).Select(x => x.Id).ToHashSet();
    }

    private static int Score(Lead lead, HashSet<Guid> engaged) =>
        LeadRules.Score(lead.Stage, lead.EstimatedValue > 0, lead.NextActionStatus == LeadTaskStatus.Open, engaged.Contains(lead.Id));
    private static bool IsStale(Lead lead, DateTime now, int staleHours) =>
        LeadRules.IsOpen(lead.Stage) && lead.NextActionStatus != LeadTaskStatus.Open && lead.UpdatedAt <= now.AddHours(-staleHours);
    private static bool IsOverdue(Lead lead, DateTime now) =>
        LeadRules.IsOpen(lead.Stage) && lead.NextActionStatus == LeadTaskStatus.Open && lead.NextActionDueAt < now;

    private async Task<object> Detail(Lead lead, CancellationToken ct)
    {
        var customer = await db.Customers.AsNoTracking().Where(x => x.Id == lead.CustomerId).Select(x => new { x.Name, x.Phone, x.WhatsApp }).SingleAsync(ct);
        return ToResponse(new LeadRow(lead, customer.Name, customer.Phone, customer.WhatsApp), await Engagement([lead], ct), (await config.Business(ct)).LeadStaleHours);
    }

    private static object ToResponse(LeadRow row, HashSet<Guid> engaged, int staleHours)
    {
        var lead = row.Lead;
        var now = DateTime.UtcNow;
        var score = Score(lead, engaged);
        return new
        {
            lead.Id,
            lead.CustomerId,
            CustomerName = row.Customer,
            row.Phone,
            row.WhatsApp,
            lead.Title,
            lead.Stage,
            lead.EstimatedValue,
            lead.Source,
            lead.Notes,
            lead.LostReason,
            lead.NextAction,
            lead.NextActionDueAt,
            lead.NextActionStatus,
            lead.NextActionCompletedAt,
            lead.QuoteId,
            lead.CreatedAt,
            lead.UpdatedAt,
            Score = score,
            IsHot = score >= LeadRules.HotThreshold,
            IsStale = IsStale(lead, now, staleHours),
            IsOverdue = IsOverdue(lead, now)
        };
    }
}
