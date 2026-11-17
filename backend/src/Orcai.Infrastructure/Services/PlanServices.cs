using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>Plan usage of the current business in the current month (Brasília).</summary>
internal static class PlanUsage
{
    public static DateTime MonthStartUtc(DateOnly date) => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
        DateTime.SpecifyKind(new DateOnly(date.Year, date.Month, 1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified), "America/Sao_Paulo", "UTC");

    public static DateOnly Month(DateOnly date) => new(date.Year, date.Month, 1);

    /// <summary>Quotes created this month, deleted drafts included (see <see cref="QuoteMonthlyUsage"/>).</summary>
    public static async Task<int> Quotes(IApplicationDbContext db, CancellationToken ct)
    {
        var month = Month(BusinessDate.Today);
        return await db.QuoteMonthlyUsages.Where(x => x.Month == month).Select(x => (int?)x.Created).SingleOrDefaultAsync(ct) ?? 0;
    }

    public static Task<int> AiMessages(IApplicationDbContext db, CancellationToken ct)
    {
        var start = MonthStartUtc(BusinessDate.Today);
        return db.AiUsageRecords.CountAsync(x => x.Feature == AiFeature.QuoteMessage && x.CreatedAt >= start, ct);
    }

    /// <summary>A customer answered by the agent counts once per day.</summary>
    public static async Task<HashSet<(Guid? Customer, DateOnly Day)>> AgentConversations(IApplicationDbContext db, CancellationToken ct)
    {
        var start = MonthStartUtc(BusinessDate.Today);
        var rows = await db.AiUsageRecords.AsNoTracking().Where(x => x.Feature == AiFeature.Agent && x.CreatedAt >= start)
            .Select(x => new { x.CustomerId, x.CreatedAt }).ToListAsync(ct);
        return rows.Select(x => (x.CustomerId, DateOnly.FromDateTime(x.CreatedAt))).ToHashSet();
    }

    /// <summary>
    /// Messages sent through the Meta API this month. Meta bills service messages beyond a monthly free tier per number,
    /// so this is what the plan cap holds back. Messages sent from the user's own app through wa.me do not count.
    /// </summary>
    public static Task<int> WhatsAppMessages(IApplicationDbContext db, CancellationToken ct)
    {
        var start = MonthStartUtc(BusinessDate.Today);
        return db.ConversationMessages.CountAsync(x => x.Direction == MessageDirection.Outbound && x.Channel == MessageChannel.WhatsApp && x.ExternalId != null && x.CreatedAt >= start, ct);
    }

    /// <summary>The cost is frozen at the model's price now; later price edits do not rewrite history.</summary>
    public static void Record(IApplicationDbContext db, Guid businessId, AiFeature feature, AiUsage usage, AiModel model, Guid? customerId) =>
        db.AiUsageRecords.Add(new AiUsageRecord
        {
            BusinessId = businessId,
            Feature = feature,
            Model = usage.Model,
            InputTokens = usage.InputTokens,
            CachedInputTokens = usage.CachedInputTokens,
            OutputTokens = usage.OutputTokens,
            EstimatedCostUsd = model.EstimateCost(usage.InputTokens, usage.CachedInputTokens, usage.OutputTokens),
            CustomerId = customerId
        });
}

public sealed class PlanService(IApplicationDbContext db, IConfigProvider config, IAiClient ai, ITokenProtector protector, IIntegrationSettings settings, INotificationContext notifications) : ServiceBase(notifications), IPlanService
{
    public Task<ServiceResult> Overview(CancellationToken ct) => Execute(async () =>
        {
            var plan = await config.CurrentPlan(ct);
            var connection = await db.WhatsAppConnections.AsNoTracking().SingleOrDefaultAsync(ct);
            var upgrade = plan.IncludesAgent ? null : await db.Plans.AsNoTracking().Where(x => x.IsActive && x.IncludesAgent).OrderBy(x => x.MonthlyPrice).FirstOrDefaultAsync(ct);
            return Ok(new
            {
                PlanCode = plan.Code,
                PlanName = plan.Name,
                plan.IncludesAgent,
                plan.MonthlyPrice,
                plan.MonthlyQuotes,
                QuotesUsed = await PlanUsage.Quotes(db, ct),
                plan.MonthlyAiMessages,
                plan.MonthlyAgentConversations,
                plan.MonthlyWhatsAppMessages,
                Upgrade = upgrade == null ? null : new { upgrade.Name, upgrade.MonthlyPrice },
                AiAvailable = ai.IsConfigured && await config.Model(plan, AiFeature.QuoteMessage, ct) != null,
                AiMessagesUsed = await PlanUsage.AiMessages(db, ct),
                AgentConversationsUsed = (await PlanUsage.AgentConversations(db, ct)).Count,
                WhatsAppMessagesUsed = await PlanUsage.WhatsAppMessages(db, ct),
                WhatsAppAvailable = protector.IsConfigured,
                WebhookUrl = settings.PublicBaseUrl + "/api/webhooks/whatsapp",
                // The token is write-only: it never leaves the server.
                Connection = connection == null ? null : new { connection.PhoneNumberId, connection.DisplayPhone, connection.AgentEnabled, connection.AgentInstructions }
            });
        });
}

public sealed class QuoteMessageService(IApplicationDbContext db, ICurrentTenant tenant, IConfigProvider config, IAiClient ai, IIntegrationSettings settings, INotificationContext notifications) : ServiceBase(notifications), IQuoteMessageService
{
    private const string LinkPlaceholder = "{{link}}";
    private static readonly Dictionary<string, string> Tones = new()
    {
        ["cordial"] = "cordial e próximo",
        ["formal"] = "formal e respeitoso",
        ["direto"] = "direto e objetivo"
    };

    public Task<ServiceResult> Generate(Guid quoteId, QuoteMessageRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            var tone = r.Tone ?? "cordial";
            if (!Tones.TryGetValue(tone, out var toneText)) return Reject("Tom inválido.", key: nameof(r.Tone));
            var quote = await db.Quotes.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == quoteId, ct);
            if (quote == null) return NotFound();
            if (quote.Status == QuoteStatus.Draft) return Reject("Envie o orçamento antes de gerar a mensagem.", NotificationKind.Conflict);
            if (quote.Status == QuoteStatus.Cancelled) return Reject("Este orçamento foi cancelado.", NotificationKind.Conflict);
            var plan = await config.CurrentPlan(ct);
            var model = await config.Model(plan, AiFeature.QuoteMessage, ct);
            if (!ai.IsConfigured || model == null) return Reject("A IA não está disponível no momento. Use a mensagem padrão.", NotificationKind.Conflict);
            var used = await PlanUsage.AiMessages(db, ct);
            if (used >= plan.MonthlyAiMessages) return Reject($"Seu plano inclui {plan.MonthlyAiMessages} mensagens com IA por mês e todas foram usadas. Use a mensagem padrão.", NotificationKind.Conflict);
            var businessName = await db.Businesses.AsNoTracking().Select(x => x.Name).SingleAsync(ct);
            var customer = await db.Customers.AsNoTracking().Where(x => x.Id == quote.CustomerId).Select(x => x.Name).SingleAsync(ct);

            // Only what the message needs goes to the provider: no document, contact data or internal notes.
            var firstName = customer.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            var items = quote.Items.OrderBy(x => x.Position).Take(10).Select(x => $"- {x.Description} ({x.Quantity:0.####}): {x.Total:0.00}");
            var data = $"Empresa: {businessName}\nCliente: {firstName}\nOrçamento: {quote.Number}\nValidade: {quote.ExpirationDate:dd/MM/yyyy}\nTotal: {quote.Total:0.00}\nItens:\n{string.Join("\n", items)}";
            var prompt = (await config.Platform(ct)).QuoteMessagePrompt.Replace("{tom}", toneText);
            AiResponse response;
            try
            {
                response = await ai.Complete(new AiRequest(model.Model, prompt, [new AiMessage("user", data)]), ct);
            }
            catch (AiUnavailableException) { return Reject("A IA não respondeu agora. Tente de novo ou use a mensagem padrão.", NotificationKind.Conflict); }

            PlanUsage.Record(db, businessId, AiFeature.QuoteMessage, response.Usage, model, quote.CustomerId);
            await db.SaveChangesAsync(ct);
            var text = response.Text?.Trim();
            if (string.IsNullOrEmpty(text) || !AiGuards.OnlyKnownAmounts(text, [quote.Total]))
                return Reject("A IA não gerou uma mensagem confiável. Tente de novo ou use a mensagem padrão.", NotificationKind.Conflict);
            var link = settings.PublicBaseUrl + "/q/" + quote.PublicToken;
            text = text.Contains(LinkPlaceholder) ? text.Replace(LinkPlaceholder, link) : text + "\n\n" + link;
            return Ok(new { Message = text, Remaining = plan.MonthlyAiMessages - used - 1 });
        });
}

public sealed class AdminService(IApplicationDbContext db, ICurrentTenant tenant, IConfigProvider config, CacheInvalidation invalidation, INotificationContext notifications,
    IValidator<AdminAccountRequest> accountValidator, PlatformClients platformClients) : ServiceBase(notifications), IAdminService
{
    public Task<ServiceResult> Usage(DateOnly? month, CancellationToken ct) => Execute(async () =>
        {
            var reference = month ?? BusinessDate.Today;
            var start = PlanUsage.MonthStartUtc(reference);
            var end = PlanUsage.MonthStartUtc(new DateOnly(reference.Year, reference.Month, 1).AddMonths(1));
            var rate = (await config.Platform(ct)).UsdToBrl;
            var plans = await db.Plans.AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync(ct);
            // Cross-tenant by design: this endpoint requires the admin policy and returns aggregates only.
            var businesses = await db.Businesses.IgnoreQueryFilters().AsNoTracking().Select(x => new { x.Id, x.Name, x.PlanCode }).ToListAsync(ct);
            var usage = await db.AiUsageRecords.IgnoreQueryFilters().AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end)
                .Select(x => new { x.BusinessId, x.Feature, x.CustomerId, x.CreatedAt, x.InputTokens, x.OutputTokens, x.EstimatedCostUsd }).ToListAsync(ct);
            var rows = businesses.Select(b =>
            {
                var own = usage.Where(x => x.BusinessId == b.Id).ToArray();
                return new
                {
                    b.Id,
                    b.Name,
                    b.PlanCode,
                    AiMessages = own.Count(x => x.Feature == AiFeature.QuoteMessage),
                    AgentConversations = own.Where(x => x.Feature == AiFeature.Agent).Select(x => (x.CustomerId, DateOnly.FromDateTime(x.CreatedAt))).Distinct().Count(),
                    InputTokens = own.Sum(x => (long)x.InputTokens),
                    OutputTokens = own.Sum(x => (long)x.OutputTokens),
                    EstimatedCostUsd = own.Sum(x => x.EstimatedCostUsd)
                };
            }).OrderByDescending(x => x.EstimatedCostUsd).ThenBy(x => x.Name).ToArray();
            return Ok(new
            {
                Month = new DateOnly(reference.Year, reference.Month, 1),
                UsdToBrl = rate,
                Plans = plans.Select(plan =>
                {
                    var own = rows.Where(x => x.PlanCode == plan.Code).ToArray();
                    var cost = own.Sum(x => x.EstimatedCostUsd);
                    return new
                    {
                        PlanCode = plan.Code,
                        PlanName = plan.Name,
                        plan.MonthlyPrice,
                        Businesses = own.Length,
                        AiMessages = own.Sum(x => x.AiMessages),
                        AgentConversations = own.Sum(x => x.AgentConversations),
                        EstimatedCostUsd = cost,
                        EstimatedCostBrl = decimal.Round(cost * rate, 2),
                        AverageCostUsd = own.Length == 0 ? 0 : decimal.Round(cost / own.Length, 4),
                        // Assignment only: there is no checkout yet, so this is not money received.
                        ListRevenueBrl = plan.MonthlyPrice * own.Length
                    };
                }),
                Businesses = rows
            });
        });

    public Task<ServiceResult> Users(string? search, int page, int pageSize, CancellationToken ct) => Execute(async () =>
        {
            page = Math.Max(page, 1);
            pageSize = pageSize <= 0 ? 25 : Math.Clamp(pageSize, 10, 100);
            var term = search?.Trim().ToLower();
            // Cross-tenant by design: account data and counters only, never the content of a business.
            var query =
                from user in db.Users.AsNoTracking()
                join b in db.Businesses.IgnoreQueryFilters().AsNoTracking() on user.Id equals b.OwnerId into owned
                from business in owned.DefaultIfEmpty()
                select new { user, business };
            if (!string.IsNullOrEmpty(term))
                query = query.Where(x => x.user.Name.ToLower().Contains(term) || x.user.Email.Contains(term) || (x.business != null && x.business.Name.ToLower().Contains(term)));
            var total = await query.CountAsync(ct);
            var blocked = await db.Users.CountAsync(x => x.BlockedAt != null, ct);
            var items = await query
                .OrderByDescending(x => x.user.IsAdmin).ThenByDescending(x => x.user.CreatedAt)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(x => new
                {
                    x.user.Id,
                    x.user.Name,
                    x.user.Email,
                    x.user.IsAdmin,
                    x.user.BlockedAt,
                    x.user.CreatedAt,
                    UsesGoogle = x.user.GoogleSubject != null,
                    LastAccessAt = db.RefreshTokens.Where(t => t.UserId == x.user.Id).Max(t => (DateTime?)t.CreatedAt),
                    BusinessId = x.business == null ? (Guid?)null : x.business.Id,
                    BusinessName = x.business == null ? null : x.business.Name,
                    BusinessDocument = x.business == null ? null : x.business.Document,
                    BusinessEmail = x.business == null ? null : x.business.Email,
                    BusinessPhone = x.business == null ? null : x.business.Phone,
                    BusinessWhatsApp = x.business == null ? null : x.business.WhatsApp,
                    BusinessAddress = x.business == null ? null : x.business.Address,
                    PlanCode = x.business == null ? null : x.business.PlanCode,
                    TrialEndsAt = x.business == null ? null : x.business.TrialEndsAt,
                    PaidThrough = x.business == null ? null : x.business.PaidThrough,
                    Customers = x.business == null ? 0 : db.Customers.IgnoreQueryFilters().Count(c => c.BusinessId == x.business.Id),
                    Quotes = x.business == null ? 0 : db.Quotes.IgnoreQueryFilters().Count(q => q.BusinessId == x.business.Id)
                })
                .ToListAsync(ct);
            return Ok(new { Total = total, Blocked = blocked, Page = page, PageSize = pageSize, Items = items });
        });

    public Task<ServiceResult> UpdateAccount(Guid userId, AdminAccountRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(accountValidator, r, ct)) return Invalid();
            var user = await db.Users.SingleOrDefaultAsync(x => x.Id == userId, ct);
            if (user is null) return NotFound();
            var email = r.Email.Trim().ToLowerInvariant();
            if (email != user.Email)
            {
                // The owner's e-mail is what makes the account admin; changing it would lock the platform out.
                if (PlatformAdmin.Is(user.Email, platformClients.AdminEmail))
                    return Reject("O e-mail do admin geral não pode ser alterado.", NotificationKind.Conflict, nameof(r.Email));
                if (await db.Users.AnyAsync(x => x.Email == email && x.Id != userId, ct))
                    return Reject("Este e-mail já é usado por outra conta.", NotificationKind.Conflict, nameof(r.Email));
            }
            user.Name = r.Name.Trim();
            user.Email = email;

            var businessId = await db.Businesses.IgnoreQueryFilters().Where(x => x.OwnerId == userId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            if (businessId != null)
            {
                if (string.IsNullOrWhiteSpace(r.BusinessName)) return Reject("Informe o nome da empresa.", key: nameof(r.BusinessName));
                tenant.BusinessId = businessId; // Scoped to this request: the write guard checks the business being edited.
                var business = await db.Businesses.SingleAsync(ct);
                business.Name = r.BusinessName.Trim();
                business.Document = Clean(r.Document);
                business.Email = Clean(r.BusinessEmail);
                business.Phone = Clean(r.Phone);
                business.WhatsApp = Clean(r.WhatsApp);
                business.Address = Clean(r.Address);
            }
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                return Reject("Este e-mail já é usado por outra conta.", NotificationKind.Conflict, nameof(r.Email));
            }
            return Ok(new { user.Id, user.Name, user.Email });
        });

    public Task<ServiceResult> Metrics(CancellationToken ct) => Execute(async () =>
        {
            var now = DateTime.UtcNow;
            var month = now.AddDays(-30);
            var adminEmail = platformClients.AdminEmail.Trim().ToLowerInvariant();
            // The platform owner's own business is not a customer.
            var businesses = await db.Businesses.IgnoreQueryFilters().AsNoTracking()
                .Where(b => !db.Users.Any(u => u.Id == b.OwnerId && u.Email == adminEmail))
                .Select(b => new { b.Id, b.CreatedAt, b.TrialEndsAt, b.PaidThrough, b.ReferredByBusinessId, b.ReferralRewardedAt })
                .ToListAsync(ct);
            var ids = businesses.Select(x => x.Id).ToList();
            var paidPayments = await db.BillingPayments.IgnoreQueryFilters().AsNoTracking()
                .Where(p => ids.Contains(p.BusinessId) && p.PaidAt != null && (p.Status == "CONFIRMED" || p.Status == "RECEIVED" || p.Status == "RECEIVED_IN_CASH"))
                .Select(p => new { p.BusinessId, PaidAt = p.PaidAt!.Value, p.CheckoutId }).ToListAsync(ct);
            var checkouts = await db.BillingCheckouts.IgnoreQueryFilters().AsNoTracking().Where(c => ids.Contains(c.BusinessId) && c.PaidAt != null)
                .Select(c => new { c.Id, c.BusinessId, c.Amount, c.Months, PaidAt = c.PaidAt!.Value }).ToListAsync(ct);

            // End customers registered by the platform's businesses.
            var customers = db.Customers.IgnoreQueryFilters().AsNoTracking().Where(c => ids.Contains(c.BusinessId));
            var customerCount = await customers.CountAsync(ct);
            var newCustomers = await customers.CountAsync(c => c.CreatedAt >= month, ct);

            var paying = businesses.Where(b => b.PaidThrough > now).ToList();
            // Monthly value of each paying business: its latest purchase spread over the months it covers.
            var mrr = paying.Sum(b => checkouts.Where(c => c.BusinessId == b.Id).OrderByDescending(c => c.PaidAt).Select(c => c.Amount / c.Months).FirstOrDefault());
            var firstPaid = paidPayments.GroupBy(p => p.BusinessId).ToDictionary(g => g.Key, g => g.Min(p => p.PaidAt));
            // Conversion of the trials that ended in the last 90 days.
            var cohort = businesses.Where(b => b.TrialEndsAt is { } end && end <= now && end > now.AddDays(-90)).ToList();
            var converted = cohort.Count(b => firstPaid.ContainsKey(b.Id));
            return Ok(new
            {
                Businesses = businesses.Count,
                Paying = paying.Count,
                Mrr = decimal.Round(mrr, 2),
                Arr = decimal.Round(mrr * 12, 2),
                TrialsActive = businesses.Count(b => b.TrialEndsAt > now && b.PaidThrough == null),
                SignupsLast30Days = businesses.Count(b => b.CreatedAt >= month),
                NewPayingLast30Days = firstPaid.Count(x => x.Value >= month),
                TrialsEndedLast90Days = cohort.Count,
                TrialConversion = cohort.Count == 0 ? 0 : decimal.Round(100m * converted / cohort.Count, 1),
                // Paid before and the paid period ended in the last 30 days without renewal.
                ChurnedLast30Days = businesses.Count(b => b.PaidThrough is { } through && through <= now && through > month),
                Referred = businesses.Count(b => b.ReferredByBusinessId != null),
                ReferralRewards = businesses.Count(b => b.ReferralRewardedAt != null),
                Customers = customerCount,
                NewCustomersLast30Days = newCustomers
            });
        });

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public Task<ServiceResult> SetBlocked(Guid userId, UserBlockRequest r, CancellationToken ct) => Execute(async () =>
        {
            var user = await db.Users.SingleOrDefaultAsync(x => x.Id == userId, ct);
            if (user is null) return NotFound();
            if (user.IsAdmin) return Reject("O admin geral não pode ser bloqueado.", NotificationKind.Conflict);
            if (r.Blocked)
            {
                user.BlockedAt ??= DateTime.UtcNow;
                await db.RefreshTokens.Where(x => x.UserId == userId && x.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
                // A blocked account must not keep answering customers or spending AI credit.
                var businessId = await db.Businesses.IgnoreQueryFilters().Where(x => x.OwnerId == userId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
                await db.WhatsAppConnections.IgnoreQueryFilters().Where(x => x.BusinessId == businessId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.AgentEnabled, false), ct);
            }
            else user.BlockedAt = null;
            await db.SaveChangesAsync(ct);
            await invalidation.Entry(CacheEntries.UserAccess(userId));
            return Ok(new { user.Id, user.BlockedAt });
        });

    public Task<ServiceResult> SetAccess(Guid businessId, BusinessAccessRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (r.Action is not ("trial" or "unlimited")) return Reject("Ação inválida.", key: nameof(r.Action));
            if (!await db.Businesses.IgnoreQueryFilters().AnyAsync(x => x.Id == businessId, ct)) return NotFound();
            tenant.BusinessId = businessId; // Scoped to this request; the write guards validate against the target business.
            var business = await db.Businesses.SingleAsync(ct);
            business.TrialEndsAt = r.Action == "trial" ? DateTime.UtcNow.AddDays(BillingRules.TrialDays) : null;
            await db.SaveChangesAsync(ct);
            await invalidation.Entry(CacheEntries.UserAccess(business.OwnerId));
            return Ok(new { business.Id, business.TrialEndsAt, business.PaidThrough });
        });

    public Task<ServiceResult> SetPlan(Guid businessId, BusinessPlanRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await db.Plans.AnyAsync(x => x.Code == r.PlanCode, ct)) return Reject("Plano inválido.", key: nameof(r.PlanCode));
            if (!await db.Businesses.IgnoreQueryFilters().AnyAsync(x => x.Id == businessId, ct)) return NotFound();
            tenant.BusinessId = businessId; // Scoped to this request; the write guards validate against the target business.
            var business = await db.Businesses.SingleAsync(ct);
            business.PlanCode = r.PlanCode;
            await db.SaveChangesAsync(ct);
            return Ok(new { business.Id, business.PlanCode });
        });
}
