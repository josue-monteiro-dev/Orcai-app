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
        services.AddScoped<IQuoteDocumentService, QuoteDocumentService>();
        services.AddScoped<IValidator<CustomerRequest>, CustomerValidator>();
        services.AddScoped<IValidator<ProductRequest>, ProductValidator>();
        services.AddScoped<IValidator<QuoteRequest>, QuoteValidator>();
        services.AddScoped<IValidator<RegisterRequest>, RegisterValidator>();
        services.AddScoped<IValidator<LoginRequest>, LoginValidator>();
        services.AddScoped<IValidator<UpdateBusinessRequest>, BusinessValidator>();
        return services;
    }
}
