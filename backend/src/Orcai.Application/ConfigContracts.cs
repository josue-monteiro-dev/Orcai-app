using FluentValidation;
using Orcai.Domain;
namespace Orcai.Application;

public interface IConfigProvider
{
    Task<PlatformSettings> Platform(CancellationToken ct);
    Task<BusinessSettings> Business(CancellationToken ct);
    Task<Plan> CurrentPlan(CancellationToken ct);
    /// <summary>The active model the plan uses for this feature. Null keeps the feature off.</summary>
    Task<AiModel?> Model(Plan plan, AiFeature feature, CancellationToken ct);
}

public record PlanRequest(string Code, string Name, string? Description, string? Badge, decimal MonthlyPrice, int MonthlyAiMessages, int MonthlyAgentConversations, int MonthlyWhatsAppMessages, bool IncludesAgent, bool IsActive, int SortOrder, Guid? MessageModelId, Guid? AgentModelId, int AnnualDiscountPercent = 0, int SemiannualDiscountPercent = 0, int MonthlyQuotes = 0);
public record AiModelRequest(string Model, string Label, decimal? InputPricePerMillionUsd, decimal? CachedInputPricePerMillionUsd, decimal? OutputPricePerMillionUsd, bool IsActive, int SortOrder);
public record PlatformSettingsRequest(string QuoteMessagePrompt, string AgentPrompt, string HandoffMessage, string? WhatsAppGraphApiVersion, int AgentQuietSeconds, int AgentBurstWaitSeconds, int AgentHistorySize, int AgentCatalogSize, int AgentMaxAttempts, int AgentMaxQuotesPerDay, int AgentKnowledgeEntries, decimal UsdToBrl, decimal PaymentFeePercent = 0);
public record BusinessSettingsRequest(int DefaultQuoteValidityDays, string? DefaultQuoteNotes, string QuoteMessageTemplate, string AgentName, string AgentTone, int LeadStaleHours, int ReactivationNoResponseDays, int ReactivationLostWindowDays, int ReactivationReturnDays, int QuoteExpiringDays, int AppointmentReminderHours);
public record KnowledgeRequest(string Title, string Content);

public sealed class PlanValidator : AbstractValidator<PlanRequest>
{
    public PlanValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches("^[a-z0-9_-]{2,30}$").WithMessage("Código: de 2 a 30 letras minúsculas, números, - ou _.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.Badge).MaximumLength(40);
        RuleFor(x => x.MonthlyPrice).InclusiveBetween(0, 999999m).PrecisionScale(18, 2, true);
        RuleFor(x => x.AnnualDiscountPercent).InclusiveBetween(0, 50).WithMessage("Desconto anual: de 0 a 50%.");
        RuleFor(x => x.SemiannualDiscountPercent).InclusiveBetween(0, 50).WithMessage("Desconto semestral: de 0 a 50%.");
        RuleFor(x => x.MonthlyQuotes).InclusiveBetween(0, 1000000).WithMessage("Orçamentos por mês: de 0 (ilimitado) a 1.000.000.");
        RuleFor(x => x.MonthlyAiMessages).InclusiveBetween(0, 1000000);
        RuleFor(x => x.MonthlyAgentConversations).InclusiveBetween(0, 1000000);
        // Meta bills service messages above 1,000 per month per number. The product promises no Meta charge.
        RuleFor(x => x.MonthlyWhatsAppMessages).InclusiveBetween(0, 1000).WithMessage("Use até 1.000 envios: acima disso a Meta cobra.");
    }
}
public sealed class AiModelValidator : AbstractValidator<AiModelRequest>
{
    public AiModelValidator()
    {
        RuleFor(x => x.Model).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Label).NotEmpty().MaximumLength(80);
        RuleFor(x => x.InputPricePerMillionUsd).InclusiveBetween(0, 10000m);
        RuleFor(x => x.CachedInputPricePerMillionUsd).InclusiveBetween(0, 10000m);
        RuleFor(x => x.OutputPricePerMillionUsd).InclusiveBetween(0, 10000m);
    }
}
public sealed class PlatformSettingsValidator : AbstractValidator<PlatformSettingsRequest>
{
    public PlatformSettingsValidator()
    {
        RuleFor(x => x.PaymentFeePercent).InclusiveBetween(0, 20).WithMessage("Taxa sobre pagamentos: de 0 a 20%.");
        RuleFor(x => x.QuoteMessagePrompt).NotEmpty().MaximumLength(8000);
        RuleFor(x => x.AgentPrompt).NotEmpty().MaximumLength(8000);
        RuleFor(x => x.HandoffMessage).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.WhatsAppGraphApiVersion).Matches("^(v[0-9]+\\.[0-9]+)?$").WithMessage("Versão no formato v00.0.");
        RuleFor(x => x.AgentQuietSeconds).InclusiveBetween(0, 120);
        RuleFor(x => x.AgentBurstWaitSeconds).InclusiveBetween(0, 300);
        RuleFor(x => x.AgentHistorySize).InclusiveBetween(1, 100);
        RuleFor(x => x.AgentCatalogSize).InclusiveBetween(1, 1000);
        RuleFor(x => x.AgentMaxAttempts).InclusiveBetween(1, 10);
        RuleFor(x => x.AgentMaxQuotesPerDay).InclusiveBetween(1, 100);
        RuleFor(x => x.AgentKnowledgeEntries).InclusiveBetween(0, 100);
        RuleFor(x => x.UsdToBrl).GreaterThan(0).LessThan(100);
    }
}
public sealed class BusinessSettingsValidator : AbstractValidator<BusinessSettingsRequest>
{
    public BusinessSettingsValidator()
    {
        RuleFor(x => x.DefaultQuoteValidityDays).InclusiveBetween(1, 365);
        RuleFor(x => x.DefaultQuoteNotes).MaximumLength(2000);
        RuleFor(x => x.QuoteMessageTemplate).NotEmpty().MaximumLength(2000)
            .Must(x => x?.Contains("{link}") == true).WithMessage("A mensagem precisa conter {link}.");
        RuleFor(x => x.AgentName).NotEmpty().MaximumLength(80);
        RuleFor(x => x.AgentTone).NotEmpty().MaximumLength(80);
        RuleFor(x => x.LeadStaleHours).InclusiveBetween(1, 720);
        RuleFor(x => x.ReactivationNoResponseDays).InclusiveBetween(1, 365);
        RuleFor(x => x.ReactivationLostWindowDays).InclusiveBetween(1, 1095);
        RuleFor(x => x.ReactivationReturnDays).InclusiveBetween(1, 1095);
        RuleFor(x => x.QuoteExpiringDays).InclusiveBetween(0, 60);
        RuleFor(x => x.AppointmentReminderHours).InclusiveBetween(1, 168);
    }
}
public sealed class KnowledgeValidator : AbstractValidator<KnowledgeRequest>
{
    public KnowledgeValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage("Informe o título.").MaximumLength(120);
        RuleFor(x => x.Content).NotEmpty().WithMessage("Escreva o conteúdo.").MaximumLength(2000);
    }
}

public interface IBusinessConfigService
{
    Task<ServiceResult> GetSettings(CancellationToken ct);
    Task<ServiceResult> SaveSettings(BusinessSettingsRequest r, CancellationToken ct);
    Task<ServiceResult> ListKnowledge(CancellationToken ct);
    Task<ServiceResult> CreateKnowledge(KnowledgeRequest r, CancellationToken ct);
    Task<ServiceResult> UpdateKnowledge(Guid id, KnowledgeRequest r, CancellationToken ct);
    Task<ServiceResult> DeleteKnowledge(Guid id, CancellationToken ct);
}
public interface IAdminConfigService
{
    Task<ServiceResult> ListPlans(CancellationToken ct);
    Task<ServiceResult> CreatePlan(PlanRequest r, CancellationToken ct);
    Task<ServiceResult> UpdatePlan(string code, PlanRequest r, CancellationToken ct);
    Task<ServiceResult> DeletePlan(string code, CancellationToken ct);
    Task<ServiceResult> ListModels(CancellationToken ct);
    Task<ServiceResult> CreateModel(AiModelRequest r, CancellationToken ct);
    Task<ServiceResult> UpdateModel(Guid id, AiModelRequest r, CancellationToken ct);
    Task<ServiceResult> DeleteModel(Guid id, CancellationToken ct);
    Task<ServiceResult> GetPlatform(CancellationToken ct);
    Task<ServiceResult> SavePlatform(PlatformSettingsRequest r, CancellationToken ct);
}
public interface IPublicPlanService
{
    Task<ServiceResult> List(CancellationToken ct);
}
