using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class ConversationService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications, IValidator<ConversationMessageRequest> validator, IConfigProvider config) : ServiceBase(notifications), IConversationService
{
    private const int ThreadLimit = 200;


    public Task<ServiceResult> List(string? search, string? filter, CancellationToken ct) => Execute(async () =>
        {
            if (filter is not (null or "" or "reply" or "waiting")) return Reject("Filtro inválido.", key: nameof(filter));
            var messages = db.ConversationMessages.AsNoTracking();
            var latest = await Latest(messages).ToListAsync(ct);
            // Who spoke last defines the state; notes and events do not change it.
            var lastSpoken = await Latest(messages.Where(x => x.Direction == MessageDirection.Inbound || x.Direction == MessageDirection.Outbound)).ToListAsync(ct);
            var state = lastSpoken.GroupBy(x => x.CustomerId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First().Direction);
            var ids = latest.Select(x => x.CustomerId).Distinct().ToArray();
            var customers = db.Customers.AsNoTracking().Where(x => ids.Contains(x.Id));
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                customers = customers.Where(x => x.Name.ToLower().Contains(term));
            }
            var names = await customers.ToDictionaryAsync(x => x.Id, ct);
            var rows = latest.GroupBy(x => x.CustomerId)
                .Where(g => names.ContainsKey(g.Key))
                .Select(g =>
                {
                    var last = g.OrderByDescending(x => x.CreatedAt).First();
                    var customer = names[g.Key];
                    state.TryGetValue(g.Key, out var spoken);
                    var hasSpoken = state.ContainsKey(g.Key);
                    return new
                    {
                        CustomerId = g.Key,
                        CustomerName = customer.Name,
                        customer.WhatsApp,
                        LastText = last.Text,
                        LastDirection = last.Direction,
                        LastAt = last.OccurredAt,
                        NeedsReply = hasSpoken && spoken == MessageDirection.Inbound,
                        WaitingCustomer = hasSpoken && spoken == MessageDirection.Outbound
                    };
                })
                .Where(x => filter is null or "" || (filter == "reply" ? x.NeedsReply : x.WaitingCustomer))
                .OrderByDescending(x => x.LastAt)
                .Take(200);
            return Ok(rows.ToArray());
        });

    public Task<ServiceResult> Thread(Guid customerId, CancellationToken ct) => Execute(async () =>
        {
            var customer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == customerId, ct);
            if (customer == null) return NotFound();
            var rows = await db.ConversationMessages.AsNoTracking().Where(x => x.CustomerId == customerId)
                .OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.CreatedAt).Take(ThreadLimit).ToListAsync(ct);
            rows.Reverse();
            var plan = await config.CurrentPlan(ct);
            var connection = await db.WhatsAppConnections.AsNoTracking().SingleOrDefaultAsync(ct);
            var state = await db.ConversationStates.AsNoTracking().SingleOrDefaultAsync(x => x.CustomerId == customerId, ct);
            return Ok(new
            {
                Customer = new { customer.Id, customer.Name, customer.Phone, customer.WhatsApp, customer.Email },
                WhatsApp = new
                {
                    Connected = plan.IncludesAgent && connection != null,
                    AgentEnabled = plan.IncludesAgent && connection is { AgentEnabled: true },
                    AgentPaused = state?.AgentPaused ?? false,
                    state?.PauseReason,
                    WindowOpen = state?.WaId != null && state.LastInboundAt >= DateTime.UtcNow.AddHours(-24),
                    QuotaReached = await PlanUsage.WhatsAppMessages(db, ct) >= plan.MonthlyWhatsAppMessages
                },
                Messages = rows.Select(ToResponse)
            });
        });

    public Task<ServiceResult> AddMessage(Guid customerId, ConversationMessageRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(validator, r, ct)) return Invalid();
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            if (!await db.Customers.AnyAsync(x => x.Id == customerId, ct)) return NotFound();
            var message = new ConversationMessage
            {
                BusinessId = businessId,
                CustomerId = customerId,
                Direction = r.Direction,
                Channel = r.Channel,
                Text = r.Text.Trim(),
                OccurredAt = r.OccurredAt?.UtcDateTime ?? DateTime.UtcNow
            };
            db.ConversationMessages.Add(message);
            await db.SaveChangesAsync(ct);
            return Created("/api/conversations/" + customerId, ToResponse(message));
        });

    public Task<ServiceResult> DeleteMessage(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var message = await db.ConversationMessages.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (message == null) return NotFound();
            if (message.Direction == MessageDirection.Event) return Reject("Eventos automáticos não podem ser removidos.", NotificationKind.Conflict);
            db.ConversationMessages.Remove(message);
            await db.SaveChangesAsync(ct);
            return NoContent();
        });

    // Joins on the max date (not a correlated subquery) so it stays translatable by every provider. Ties are resolved by the caller.
    private static IQueryable<ConversationMessage> Latest(IQueryable<ConversationMessage> messages) =>
        messages.Join(
            messages.GroupBy(x => x.CustomerId).Select(g => new { CustomerId = g.Key, OccurredAt = g.Max(x => x.OccurredAt) }),
            m => new { m.CustomerId, m.OccurredAt },
            g => new { g.CustomerId, g.OccurredAt },
            (m, _) => m);

    private static object ToResponse(ConversationMessage x) => new { x.Id, x.CustomerId, x.Direction, x.Channel, x.Text, x.OccurredAt, x.QuoteId, x.IsAgent };
}
