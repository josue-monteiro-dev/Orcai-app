using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>Reads the configuration through the cache and once per scope. The services that write it clear the cache, so a change applies from the next request on.</summary>
public sealed class ConfigProvider(IApplicationDbContext db, ICurrentTenant tenant, HybridCache cache) : IConfigProvider
{
    private PlatformSettings? platform;
    private BusinessSettings? business;

    public async Task<PlatformSettings> Platform(CancellationToken ct) =>
        platform ??= await cache.GetOrCreateAsync(CacheEntries.PlatformSettings,
            async token => await db.PlatformSettings.AsNoTracking().SingleAsync(token),
            CacheEntries.Configuration, CacheEntries.PlatformTags, ct);

    public async Task<BusinessSettings> Business(CancellationToken ct)
    {
        if (business != null) return business;
        // No tenant means no row can be read, and that answer must not stay cached.
        if (tenant.BusinessId is not Guid id) return business = new BusinessSettings();
        return business = await cache.GetOrCreateAsync(CacheEntries.BusinessSettings(id),
            async token => await db.BusinessSettings.AsNoTracking().SingleOrDefaultAsync(token) ?? new BusinessSettings(),
            CacheEntries.Configuration, cancellationToken: ct);
    }

    public async Task<Plan> CurrentPlan(CancellationToken ct)
    {
        var code = await db.Businesses.AsNoTracking().Select(x => x.PlanCode).SingleAsync(ct);
        return await cache.GetOrCreateAsync(CacheEntries.Plan(code),
            async token => await db.Plans.AsNoTracking().SingleAsync(x => x.Code == code, token),
            CacheEntries.Configuration, CacheEntries.PlatformTags, ct);
    }

    public async Task<AiModel?> Model(Plan plan, AiFeature feature, CancellationToken ct)
    {
        var id = feature == AiFeature.Agent ? plan.AgentModelId : plan.MessageModelId;
        if (id is not Guid modelId) return null;
        return await cache.GetOrCreateAsync(CacheEntries.Model(modelId),
            async token => await db.AiModels.AsNoTracking().SingleOrDefaultAsync(x => x.Id == modelId && x.IsActive, token),
            CacheEntries.Configuration, CacheEntries.PlatformTags, ct);
    }
}

public sealed class BusinessConfigService(IApplicationDbContext db, ICurrentTenant tenant, CacheInvalidation invalidation, INotificationContext notifications, IValidator<BusinessSettingsRequest> settingsValidator, IValidator<KnowledgeRequest> knowledgeValidator) : ServiceBase(notifications), IBusinessConfigService
{
    private const int MaxKnowledgeEntries = 100;

    public Task<ServiceResult> GetSettings(CancellationToken ct) => Execute(async () =>
        Ok(ToResponse(await db.BusinessSettings.AsNoTracking().SingleOrDefaultAsync(ct) ?? new BusinessSettings())));

    public Task<ServiceResult> SaveSettings(BusinessSettingsRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(settingsValidator, r, ct)) return Invalid();
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            var settings = await db.BusinessSettings.SingleOrDefaultAsync(ct);
            if (settings == null)
            {
                settings = new BusinessSettings { BusinessId = businessId };
                db.BusinessSettings.Add(settings);
            }
            settings.DefaultQuoteValidityDays = r.DefaultQuoteValidityDays;
            settings.DefaultQuoteNotes = string.IsNullOrWhiteSpace(r.DefaultQuoteNotes) ? null : r.DefaultQuoteNotes.Trim();
            settings.QuoteMessageTemplate = r.QuoteMessageTemplate.Trim();
            settings.AgentName = r.AgentName.Trim();
            settings.AgentTone = r.AgentTone.Trim();
            settings.LeadStaleHours = r.LeadStaleHours;
            settings.ReactivationNoResponseDays = r.ReactivationNoResponseDays;
            settings.ReactivationLostWindowDays = r.ReactivationLostWindowDays;
            settings.ReactivationReturnDays = r.ReactivationReturnDays;
            settings.QuoteExpiringDays = r.QuoteExpiringDays;
            settings.AppointmentReminderHours = r.AppointmentReminderHours;
            settings.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await invalidation.Entry(CacheEntries.BusinessSettings(businessId));
            return Ok(ToResponse(settings));
        });

    public Task<ServiceResult> ListKnowledge(CancellationToken ct) => Execute(async () =>
    {
        var rows = await db.KnowledgeEntries.AsNoTracking().OrderBy(x => x.Title).ToListAsync(ct);
        return Ok(rows.Select(x => new { x.Id, x.Title, x.Content }));
    });

    public Task<ServiceResult> CreateKnowledge(KnowledgeRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(knowledgeValidator, r, ct)) return Invalid();
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            if (await db.KnowledgeEntries.CountAsync(ct) >= MaxKnowledgeEntries) return Reject($"Limite de {MaxKnowledgeEntries} informações atingido.", NotificationKind.Conflict);
            var entry = new KnowledgeEntry { BusinessId = businessId, Title = r.Title.Trim(), Content = r.Content.Trim() };
            db.KnowledgeEntries.Add(entry);
            await db.SaveChangesAsync(ct);
            return Created("/api/knowledge/" + entry.Id, new { entry.Id, entry.Title, entry.Content });
        });

    public Task<ServiceResult> UpdateKnowledge(Guid id, KnowledgeRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(knowledgeValidator, r, ct)) return Invalid();
            var entry = await db.KnowledgeEntries.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (entry == null) return NotFound();
            entry.Title = r.Title.Trim();
            entry.Content = r.Content.Trim();
            await db.SaveChangesAsync(ct);
            return Ok(new { entry.Id, entry.Title, entry.Content });
        });

    public Task<ServiceResult> DeleteKnowledge(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var entry = await db.KnowledgeEntries.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (entry == null) return NotFound();
            db.KnowledgeEntries.Remove(entry);
            await db.SaveChangesAsync(ct);
            return NoContent();
        });

    private static object ToResponse(BusinessSettings x) => new
    {
        x.DefaultQuoteValidityDays,
        x.DefaultQuoteNotes,
        x.QuoteMessageTemplate,
        x.AgentName,
        x.AgentTone,
        x.LeadStaleHours,
        x.ReactivationNoResponseDays,
        x.ReactivationLostWindowDays,
        x.ReactivationReturnDays,
        x.QuoteExpiringDays,
        x.AppointmentReminderHours
    };
}

public sealed class AdminConfigService(IApplicationDbContext db, CacheInvalidation invalidation, INotificationContext notifications, IValidator<PlanRequest> planValidator, IValidator<AiModelRequest> modelValidator, IValidator<PlatformSettingsRequest> settingsValidator) : ServiceBase(notifications), IAdminConfigService
{
    public Task<ServiceResult> ListPlans(CancellationToken ct) => Execute(async () =>
        Ok(await db.Plans.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync(ct)));

    public Task<ServiceResult> CreatePlan(PlanRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(planValidator, r, ct)) return Invalid();
            var code = r.Code.Trim().ToLowerInvariant();
            if (await db.Plans.AnyAsync(x => x.Code == code, ct)) return Reject("Já existe um plano com este código.", NotificationKind.Conflict, nameof(r.Code));
            var error = await CheckModels(r, ct); if (error != null) return error;
            var plan = new Plan { Code = code };
            Apply(r, plan);
            db.Plans.Add(plan);
            await SaveAndClear(ct);
            return Created("/api/admin/plans/" + code, plan);
        });

    public Task<ServiceResult> UpdatePlan(string code, PlanRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(planValidator, r with { Code = code }, ct)) return Invalid();
            var plan = await db.Plans.SingleOrDefaultAsync(x => x.Code == code, ct);
            if (plan == null) return NotFound();
            if (code == Plan.DefaultCode && !r.IsActive) return Reject("O plano padrão de novas contas não pode ser desativado.", NotificationKind.Conflict);
            var error = await CheckModels(r, ct); if (error != null) return error;
            Apply(r, plan);
            await SaveAndClear(ct);
            return Ok(plan);
        });

    public Task<ServiceResult> DeletePlan(string code, CancellationToken ct) => Execute(async () =>
        {
            var plan = await db.Plans.SingleOrDefaultAsync(x => x.Code == code, ct);
            if (plan == null) return NotFound();
            if (code == Plan.DefaultCode) return Reject("O plano padrão de novas contas não pode ser excluído.", NotificationKind.Conflict);
            if (await db.Businesses.IgnoreQueryFilters().AnyAsync(x => x.PlanCode == code, ct))
                return Reject("Há empresas neste plano. Desative-o para tirá-lo da lista pública.", NotificationKind.Conflict);
            db.Plans.Remove(plan);
            await SaveAndClear(ct);
            return NoContent();
        });

    public Task<ServiceResult> ListModels(CancellationToken ct) => Execute(async () =>
        Ok(await db.AiModels.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Label).ToListAsync(ct)));

    public Task<ServiceResult> CreateModel(AiModelRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(modelValidator, r, ct)) return Invalid();
            if (await db.AiModels.AnyAsync(x => x.Model == r.Model.Trim(), ct)) return Reject("Este modelo já está cadastrado.", NotificationKind.Conflict, nameof(r.Model));
            var model = new AiModel();
            Apply(r, model);
            db.AiModels.Add(model);
            await SaveAndClear(ct);
            return Created("/api/admin/models/" + model.Id, model);
        });

    public Task<ServiceResult> UpdateModel(Guid id, AiModelRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(modelValidator, r, ct)) return Invalid();
            var model = await db.AiModels.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (model == null) return NotFound();
            Apply(r, model);
            await SaveAndClear(ct);
            return Ok(model);
        });

    public Task<ServiceResult> DeleteModel(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var model = await db.AiModels.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (model == null) return NotFound();
            if (await db.Plans.AnyAsync(x => x.MessageModelId == id || x.AgentModelId == id, ct))
                return Reject("Há planos usando este modelo. Troque o modelo deles antes de excluir.", NotificationKind.Conflict);
            db.AiModels.Remove(model);
            await SaveAndClear(ct);
            return NoContent();
        });

    public Task<ServiceResult> GetPlatform(CancellationToken ct) => Execute(async () =>
        Ok(await db.PlatformSettings.AsNoTracking().SingleAsync(ct)));

    public Task<ServiceResult> SavePlatform(PlatformSettingsRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(settingsValidator, r, ct)) return Invalid();
            var settings = await db.PlatformSettings.SingleAsync(ct);
            settings.QuoteMessagePrompt = r.QuoteMessagePrompt.Trim();
            settings.AgentPrompt = r.AgentPrompt.Trim();
            settings.HandoffMessage = r.HandoffMessage.Trim();
            settings.WhatsAppGraphApiVersion = r.WhatsAppGraphApiVersion?.Trim() ?? "";
            settings.AgentQuietSeconds = r.AgentQuietSeconds;
            settings.AgentBurstWaitSeconds = r.AgentBurstWaitSeconds;
            settings.AgentHistorySize = r.AgentHistorySize;
            settings.AgentCatalogSize = r.AgentCatalogSize;
            settings.AgentMaxAttempts = r.AgentMaxAttempts;
            settings.AgentMaxQuotesPerDay = r.AgentMaxQuotesPerDay;
            settings.AgentKnowledgeEntries = r.AgentKnowledgeEntries;
            settings.UsdToBrl = r.UsdToBrl;
            settings.PaymentFeePercent = r.PaymentFeePercent;
            settings.UpdatedAt = DateTime.UtcNow;
            await SaveAndClear(ct);
            return Ok(settings);
        });

    private async Task SaveAndClear(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        await invalidation.Platform();
    }

    private async Task<ServiceResult?> CheckModels(PlanRequest r, CancellationToken ct)
    {
        var ids = new[] { r.MessageModelId, r.AgentModelId }.Where(x => x != null).Select(x => x!.Value).Distinct().ToArray();
        if (await db.AiModels.CountAsync(x => ids.Contains(x.Id), ct) != ids.Length) return Reject("Modelo de IA inválido.", key: nameof(r.MessageModelId));
        return null;
    }

    private static void Apply(PlanRequest r, Plan plan)
    {
        plan.Name = r.Name.Trim();
        plan.Description = r.Description?.Trim() ?? "";
        plan.Badge = string.IsNullOrWhiteSpace(r.Badge) ? null : r.Badge.Trim();
        plan.MonthlyPrice = r.MonthlyPrice;
        plan.AnnualDiscountPercent = r.AnnualDiscountPercent;
        plan.SemiannualDiscountPercent = r.SemiannualDiscountPercent;
        plan.MonthlyQuotes = r.MonthlyQuotes;
        plan.MonthlyAiMessages = r.MonthlyAiMessages;
        plan.MonthlyAgentConversations = r.MonthlyAgentConversations;
        plan.MonthlyWhatsAppMessages = r.MonthlyWhatsAppMessages;
        plan.IncludesAgent = r.IncludesAgent;
        plan.IsActive = r.IsActive;
        plan.SortOrder = r.SortOrder;
        plan.MessageModelId = r.MessageModelId;
        plan.AgentModelId = r.AgentModelId;
        plan.UpdatedAt = DateTime.UtcNow;
    }

    private static void Apply(AiModelRequest r, AiModel model)
    {
        model.Model = r.Model.Trim();
        model.Label = r.Label.Trim();
        model.InputPricePerMillionUsd = r.InputPricePerMillionUsd;
        model.CachedInputPricePerMillionUsd = r.CachedInputPricePerMillionUsd;
        model.OutputPricePerMillionUsd = r.OutputPricePerMillionUsd;
        model.IsActive = r.IsActive;
        model.SortOrder = r.SortOrder;
        model.UpdatedAt = DateTime.UtcNow;
    }
}

public sealed record PublicPlan(string Code, string Name, string Description, string? Badge, decimal MonthlyPrice, int MonthlyAiMessages, int MonthlyAgentConversations, bool IncludesAgent,
    decimal? AnnualPrice, int AnnualDiscountPercent, decimal? SemiannualPrice, int SemiannualDiscountPercent, int MonthlyQuotes);

public sealed class PublicPlanService(IApplicationDbContext db, HybridCache cache, INotificationContext notifications) : ServiceBase(notifications), IPublicPlanService
{
    public Task<ServiceResult> List(CancellationToken ct) => Execute(async () =>
        Ok(await cache.GetOrCreateAsync(CacheEntries.PublicPlans, async token =>
        {
            var rows = await db.Plans.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync(token);
            // Only what a visitor needs: model choice and internal fields stay private.
            return rows.Select(x => new PublicPlan(x.Code, x.Name, x.Description, x.Badge, x.MonthlyPrice, x.MonthlyAiMessages, x.MonthlyAgentConversations, x.IncludesAgent,
                x.AnnualPrice, x.AnnualDiscountPercent, x.SemiannualPrice, x.SemiannualDiscountPercent, x.MonthlyQuotes)).ToList();
        }, CacheEntries.Configuration, CacheEntries.PlatformTags, ct)));
}
