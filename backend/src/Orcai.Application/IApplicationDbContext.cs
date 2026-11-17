using Microsoft.EntityFrameworkCore;
using Orcai.Domain;
namespace Orcai.Application;

// Persistence contract. Tenant filters and write guards remain in the EF implementation.
public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<PasswordResetToken> PasswordResetTokens { get; }
    DbSet<LegalDocument> LegalDocuments { get; }
    DbSet<Business> Businesses { get; }
    DbSet<BusinessEmail> BusinessEmails { get; }
    DbSet<PaymentAccount> PaymentAccounts { get; }
    DbSet<Customer> Customers { get; }
    DbSet<ProductService> Products { get; }
    DbSet<Quote> Quotes { get; }
    DbSet<QuoteItem> QuoteItems { get; }
    DbSet<Charge> Charges { get; }
    DbSet<Lead> Leads { get; }
    DbSet<LeadTaskHistory> LeadTaskHistory { get; }
    DbSet<Appointment> Appointments { get; }
    DbSet<ConversationMessage> ConversationMessages { get; }
    DbSet<AppNotification> AppNotifications { get; }
    DbSet<AiUsageRecord> AiUsageRecords { get; }
    DbSet<QuoteMonthlyUsage> QuoteMonthlyUsages { get; }
    DbSet<WhatsAppConnection> WhatsAppConnections { get; }
    DbSet<ConversationState> ConversationStates { get; }
    DbSet<Plan> Plans { get; }
    DbSet<AiModel> AiModels { get; }
    DbSet<PlatformSettings> PlatformSettings { get; }
    DbSet<BusinessSettings> BusinessSettings { get; }
    DbSet<KnowledgeEntry> KnowledgeEntries { get; }
    DbSet<BillingCheckout> BillingCheckouts { get; }
    DbSet<BusinessLogo> BusinessLogos { get; }
    DbSet<BillingPayment> BillingPayments { get; }
    DbSet<ProcessedBillingWebhook> ProcessedBillingWebhooks { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    void ClearTracking();
    /// <summary>Transactions and row locks, for writes that must not run in parallel.</summary>
    Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade Database { get; }
}
