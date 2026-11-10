using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Orcai.Application;
using Orcai.Infrastructure.Services;
namespace Orcai.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOrcaiServices(this IServiceCollection services)
    {
        services.AddScoped<CurrentTenant>();
        services.AddSingleton<CacheInvalidation>();
        services.AddSingleton<PlatformClients>();
        services.AddSingleton<Lifecycle>();
        services.AddScoped<IReferralService, ReferralService>();
        services.AddScoped<IPaymentAccountService, PaymentAccountService>();
        services.AddScoped<IValidator<PaymentAccountRequest>, PaymentAccountValidator>();
        services.AddScoped<QuoteCheckoutPayments>();
        services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<OrcaiDbContext>());
        services.AddScoped<INotificationContext, NotificationContext>();
        services.AddScoped<ITenantService, TenantService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IQuoteService, QuoteService>();
        services.AddScoped<IPublicQuoteService, PublicQuoteService>();
        services.AddScoped<IChargeService, ChargeService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();
        services.AddScoped<MfaVerifier>();
        services.AddScoped<IMfaService, MfaService>();
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.AddScoped<ILegalService, LegalService>();
        services.AddScoped<IValidator<ForgotPasswordRequest>, ForgotPasswordValidator>();
        services.AddScoped<IValidator<ResetPasswordRequest>, ResetPasswordValidator>();
        services.AddScoped<IQuoteDocumentService, QuoteDocumentService>();
        services.AddScoped<QuoteActivity>();
        services.AddScoped<IConfigProvider, ConfigProvider>();
        services.AddScoped<IBusinessConfigService, BusinessConfigService>();
        services.AddScoped<IAdminConfigService, AdminConfigService>();
        services.AddScoped<IPublicPlanService, PublicPlanService>();
        services.AddScoped<IValidator<PlanRequest>, PlanValidator>();
        services.AddScoped<IValidator<AiModelRequest>, AiModelValidator>();
        services.AddScoped<IValidator<PlatformSettingsRequest>, PlatformSettingsValidator>();
        services.AddScoped<IValidator<BusinessSettingsRequest>, BusinessSettingsValidator>();
        services.AddScoped<IValidator<KnowledgeRequest>, KnowledgeValidator>();
        services.AddScoped<IPlanService, PlanService>();
        services.AddScoped<IQuoteMessageService, QuoteMessageService>();
        services.AddScoped<IWhatsAppService, WhatsAppService>();
        services.AddScoped<IAgentInbox, AgentInbox>();
        services.AddScoped<AgentTurn>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IValidator<WhatsAppConnectionRequest>, WhatsAppConnectionValidator>();
        services.AddScoped<ICrmService, CrmService>();
        services.AddScoped<IAgendaService, AgendaService>();
        services.AddScoped<IConversationService, ConversationService>();
        services.AddScoped<IAppNotificationService, AppNotificationService>();
        services.AddScoped<IValidator<LeadRequest>, LeadValidator>();
        services.AddScoped<IValidator<LeadTaskRequest>, LeadTaskValidator>();
        services.AddScoped<IValidator<AppointmentRequest>, AppointmentValidator>();
        services.AddScoped<IValidator<ConversationMessageRequest>, ConversationMessageValidator>();
        services.AddScoped<IValidator<CustomerRequest>, CustomerValidator>();
        services.AddScoped<IValidator<ProductRequest>, ProductValidator>();
        services.AddScoped<IValidator<QuoteRequest>, QuoteValidator>();
        services.AddScoped<IValidator<RegisterRequest>, RegisterValidator>();
        services.AddScoped<IValidator<LoginRequest>, LoginValidator>();
        services.AddScoped<IValidator<UpdateBusinessRequest>, BusinessValidator>();
        services.AddScoped<IValidator<AdminAccountRequest>, AdminAccountValidator>();
        return services;
    }
}
