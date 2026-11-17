using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;

namespace Orcai.Infrastructure;

public sealed class OrcaiDbContext(DbContextOptions<OrcaiDbContext> options, ICurrentTenant tenant) : DbContext(options), IApplicationDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<LegalDocument> LegalDocuments => Set<LegalDocument>();
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<BusinessEmail> BusinessEmails => Set<BusinessEmail>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<ProductService> Products => Set<ProductService>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteItem> QuoteItems => Set<QuoteItem>();
    public DbSet<Charge> Charges => Set<Charge>();
    public DbSet<PaymentAccount> PaymentAccounts => Set<PaymentAccount>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<LeadTaskHistory> LeadTaskHistory => Set<LeadTaskHistory>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<ConversationMessage> ConversationMessages => Set<ConversationMessage>();
    public DbSet<AppNotification> AppNotifications => Set<AppNotification>();
    public DbSet<AiUsageRecord> AiUsageRecords => Set<AiUsageRecord>();
    public DbSet<QuoteMonthlyUsage> QuoteMonthlyUsages => Set<QuoteMonthlyUsage>();
    public DbSet<WhatsAppConnection> WhatsAppConnections => Set<WhatsAppConnection>();
    public DbSet<ConversationState> ConversationStates => Set<ConversationState>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<AiModel> AiModels => Set<AiModel>();
    public DbSet<PlatformSettings> PlatformSettings => Set<PlatformSettings>();
    public DbSet<BusinessSettings> BusinessSettings => Set<BusinessSettings>();
    public DbSet<KnowledgeEntry> KnowledgeEntries => Set<KnowledgeEntry>();
    public DbSet<BillingCheckout> BillingCheckouts => Set<BillingCheckout>();
    public DbSet<BusinessLogo> BusinessLogos => Set<BusinessLogo>();
    public DbSet<BillingPayment> BillingPayments => Set<BillingPayment>();
    public DbSet<ProcessedBillingWebhook> ProcessedBillingWebhooks => Set<ProcessedBillingWebhook>();
    public void ClearTracking() => ChangeTracker.Clear();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().HasIndex(x => x.Email).IsUnique();
        b.Entity<User>().HasIndex(x => x.GoogleSubject).IsUnique();
        b.Entity<User>().Property(x => x.Email).HasMaxLength(254);
        b.Entity<User>().Property(x => x.Name).HasMaxLength(160);
        b.Entity<User>().Property(x => x.GoogleSubject).HasMaxLength(255);
        b.Entity<User>().Property(x => x.IsAdmin).HasDefaultValue(false);
        b.Entity<RefreshToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<RefreshToken>().Property(x => x.TokenHash).HasMaxLength(64);
        b.Entity<RefreshToken>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<User>().Property(x => x.TotpSecret).HasMaxLength(256);
        b.Entity<User>().Property(x => x.TotpRecoveryCodes).HasMaxLength(1024);
        b.Entity<PasswordResetToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<PasswordResetToken>().Property(x => x.TokenHash).HasMaxLength(64);
        b.Entity<PasswordResetToken>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<LegalDocument>().HasIndex(x => x.Code).IsUnique();
        b.Entity<LegalDocument>().Property(x => x.Code).HasMaxLength(32);
        b.Entity<Business>().HasIndex(x => x.OwnerId).IsUnique();
        b.Entity<Business>().HasIndex(x => x.ReferralCode).IsUnique();
        b.Entity<Business>().HasIndex(x => x.ReferredByBusinessId);
        b.Entity<Business>().Property(x => x.ReferralCode).HasMaxLength(12);
        b.Entity<Business>().Property(x => x.Segment).HasMaxLength(30);
        // Lifecycle e-mails are platform records, written by the worker for any business: no tenant filter.
        b.Entity<BusinessEmail>().Property(x => x.Kind).HasMaxLength(80);
        b.Entity<BusinessEmail>().HasIndex(x => new { x.BusinessId, x.Kind }).IsUnique();
        b.Entity<BusinessEmail>().HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Business>().HasOne<User>().WithOne().HasForeignKey<Business>(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Business>().Property(x => x.NextQuoteNumber).IsConcurrencyToken();
        b.Entity<Business>().HasQueryFilter(x => tenant.BusinessId != null && x.Id == tenant.BusinessId);
        ConfigureTenant<Customer>(b);
        ConfigureTenant<ProductService>(b);
        ConfigureTenant<Quote>(b);
        ConfigureTenant<QuoteItem>(b);
        ConfigureTenant<Charge>(b);
        b.Entity<Customer>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        // Each business of the platform appears once in the admin's CRM; null (every other customer) repeats freely.
        b.Entity<Customer>().HasIndex(x => new { x.BusinessId, x.PlatformBusinessId }).IsUnique();
        b.Entity<ProductService>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<Quote>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<QuoteItem>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<Charge>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<Charge>().Property(x => x.ProviderCheckoutId).HasMaxLength(100);
        b.Entity<Charge>().Property(x => x.CheckoutUrl).HasMaxLength(300);
        b.Entity<Charge>().Property(x => x.ProviderPaymentId).HasMaxLength(100);
        b.Entity<Charge>().HasIndex(x => x.ProviderCheckoutId);
        ConfigureTenant<PaymentAccount>(b);
        b.Entity<PaymentAccount>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<PaymentAccount>().HasIndex(x => x.BusinessId).IsUnique();
        b.Entity<PaymentAccount>().Property(x => x.ProviderAccountId).HasMaxLength(100);
        b.Entity<PaymentAccount>().Property(x => x.WalletId).HasMaxLength(100);
        b.Entity<PaymentAccount>().Property(x => x.ApiKey).HasMaxLength(1000);
        b.Entity<PaymentAccount>().Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Entity<Quote>().HasIndex(x => new { x.BusinessId, x.Number }).IsUnique();
        b.Entity<Quote>().Property(x => x.Version).IsConcurrencyToken();
        b.Entity<Charge>().Property(x => x.Version).IsConcurrencyToken();
        b.Entity<Quote>().HasIndex(x => x.PublicToken).IsUnique();
        b.Entity<Quote>().Property(x => x.PublicToken).HasMaxLength(64);
        b.Entity<Quote>().HasIndex(x => new { x.BusinessId, x.Status });
        b.Entity<Quote>().HasOne<Customer>().WithMany().HasForeignKey(x => new { x.CustomerId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<QuoteItem>().HasOne<Quote>().WithMany(x => x.Items).HasForeignKey(x => new { x.QuoteId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<QuoteItem>().HasOne<ProductService>().WithMany().HasForeignKey(x => new { x.ProductServiceId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Charge>().HasOne<Quote>().WithMany().HasForeignKey(x => new { x.QuoteId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Charge>().HasOne<Customer>().WithMany().HasForeignKey(x => new { x.CustomerId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Charge>().HasIndex(x => new { x.BusinessId, x.QuoteId }).IsUnique();
        b.Entity<Charge>().HasIndex(x => new { x.BusinessId, x.Status });
        ConfigureCrm(b);
        ConfigureAi(b);
        foreach (var entity in b.Model.GetEntityTypes())
        {
            foreach (var p in entity.GetProperties())
            {
                if (p.ClrType == typeof(decimal)) { p.SetPrecision(18); p.SetScale(p.Name == "Quantity" || p.Name.EndsWith("PerMillionUsd") || p.Name == nameof(Domain.PlatformSettings.UsdToBrl) ? 4 : p.Name == nameof(AiUsageRecord.EstimatedCostUsd) ? 6 : 2); }
                if (p.ClrType == typeof(string) && p.GetMaxLength() == null) p.SetMaxLength(2048);
            }
        }
        b.Entity<Quote>().Property(x => x.Status).HasConversion<string>();
        b.Entity<Charge>().Property(x => x.Status).HasConversion<string>();
        b.Entity<Charge>().Property(x => x.PaymentMethod).HasConversion<string>();
    }
    private void ConfigureAi(ModelBuilder b)
    {
        ConfigureTenant<AiUsageRecord>(b);
        ConfigureTenant<WhatsAppConnection>(b);
        ConfigureTenant<ConversationState>(b);
        b.Entity<AiUsageRecord>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        ConfigureTenant<QuoteMonthlyUsage>(b);
        b.Entity<QuoteMonthlyUsage>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<QuoteMonthlyUsage>().HasIndex(x => new { x.BusinessId, x.Month }).IsUnique();
        b.Entity<WhatsAppConnection>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<ConversationState>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);

        ConfigureConfiguration(b);
        // Usage outlives the customer: it is what the plan cost, and holds only an opaque id.
        b.Entity<AiUsageRecord>().Property(x => x.Feature).HasConversion<string>().HasMaxLength(20);
        b.Entity<AiUsageRecord>().Property(x => x.Model).HasMaxLength(80);
        b.Entity<AiUsageRecord>().HasIndex(x => new { x.BusinessId, x.Feature, x.CreatedAt });
        // One number belongs to one business, and the webhook finds the tenant through it.
        b.Entity<WhatsAppConnection>().HasIndex(x => x.PhoneNumberId).IsUnique();
        b.Entity<WhatsAppConnection>().HasIndex(x => x.BusinessId).IsUnique();
        b.Entity<WhatsAppConnection>().Property(x => x.PhoneNumberId).HasMaxLength(64);
        b.Entity<ConversationState>().HasIndex(x => new { x.BusinessId, x.CustomerId }).IsUnique();
        b.Entity<ConversationState>().HasOne<Customer>().WithMany().HasForeignKey(x => new { x.CustomerId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ConversationState>().Property(x => x.WaId).HasMaxLength(20);
        b.Entity<ConversationMessage>().Property(x => x.AgentStatus).HasConversion<string>().HasMaxLength(20).HasDefaultValue(AgentMessageStatus.None);
        b.Entity<ConversationMessage>().Property(x => x.Text).HasMaxLength(4096);
        b.Entity<ConversationMessage>().Property(x => x.PreparedReply).HasMaxLength(4096);
        b.Entity<ConversationMessage>().Property(x => x.ExternalId).HasMaxLength(256);
        b.Entity<ConversationMessage>().HasIndex(x => new { x.BusinessId, x.ExternalId }).IsUnique();
        b.Entity<ConversationMessage>().HasIndex(x => x.AgentStatus);
    }
    private void ConfigureConfiguration(ModelBuilder b)
    {
        // Platform tables are shared by all businesses, so they have no tenant filter. Writes go through the admin policy.
        b.Entity<Plan>().HasKey(x => x.Code);
        b.Entity<Plan>().Property(x => x.Code).HasMaxLength(30);
        b.Entity<Plan>().Property(x => x.Name).HasMaxLength(80);
        b.Entity<Plan>().Property(x => x.Description).HasMaxLength(500);
        b.Entity<Plan>().Property(x => x.Badge).HasMaxLength(40);
        b.Entity<Plan>().HasOne<AiModel>().WithMany().HasForeignKey(x => x.MessageModelId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Plan>().HasOne<AiModel>().WithMany().HasForeignKey(x => x.AgentModelId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Business>().Property(x => x.PlanCode).HasMaxLength(30).HasDefaultValue(Plan.DefaultCode);
        b.Entity<Business>().HasOne<Plan>().WithMany().HasForeignKey(x => x.PlanCode).OnDelete(DeleteBehavior.Restrict);
        b.Entity<AiModel>().Property(x => x.Provider).HasMaxLength(40);
        b.Entity<AiModel>().Property(x => x.Model).HasMaxLength(80);
        b.Entity<AiModel>().Property(x => x.Label).HasMaxLength(80);
        b.Entity<AiModel>().HasIndex(x => x.Model).IsUnique();
        b.Entity<PlatformSettings>().Property(x => x.Id).ValueGeneratedNever();
        b.Entity<PlatformSettings>().Property(x => x.QuoteMessagePrompt).HasMaxLength(8000);
        b.Entity<PlatformSettings>().Property(x => x.AgentPrompt).HasMaxLength(8000);
        b.Entity<PlatformSettings>().Property(x => x.HandoffMessage).HasMaxLength(1000);
        b.Entity<PlatformSettings>().Property(x => x.WhatsAppGraphApiVersion).HasMaxLength(20);
        ConfigureTenant<BusinessSettings>(b);
        ConfigureTenant<KnowledgeEntry>(b);
        b.Entity<BusinessSettings>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<KnowledgeEntry>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<BusinessSettings>().HasIndex(x => x.BusinessId).IsUnique();
        b.Entity<BusinessSettings>().Property(x => x.AgentName).HasMaxLength(80);
        b.Entity<BusinessSettings>().Property(x => x.AgentTone).HasMaxLength(80);
        b.Entity<KnowledgeEntry>().Property(x => x.Title).HasMaxLength(120);
        ConfigureBilling(b);
        ConfigureTenant<BusinessLogo>(b);
        b.Entity<BusinessLogo>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<BusinessLogo>().HasIndex(x => x.BusinessId).IsUnique();
        b.Entity<BusinessLogo>().Property(x => x.ContentType).HasMaxLength(20);

        b.Entity<AiModel>().HasData(new AiModel
        {
            Id = ConfigurationSeed.DefaultModelId,
            Model = "gpt-6.1-sol",
            Label = "GPT 6.1 Sol",
            InputPricePerMillionUsd = 2.00m,
            CachedInputPricePerMillionUsd = 2.00m,
            OutputPricePerMillionUsd = 10.00m,
            UpdatedAt = ConfigurationSeed.SeededAt
        });
        b.Entity<Plan>().HasData(
            new Plan
            {
                Code = Plan.DefaultCode,
                Name = "Básico",
                Description = "Para quem envia poucos orçamentos por mês: até 15 orçamentos, com a IA escrevendo a mensagem de envio.",
                MonthlyPrice = 24.90m,
                SemiannualDiscountPercent = 12,
                AnnualDiscountPercent = 18,
                MonthlyQuotes = 15,
                MonthlyAiMessages = 20,
                SortOrder = 1,
                MessageModelId = ConfigurationSeed.DefaultModelId,
                UpdatedAt = ConfigurationSeed.SeededAt
            },
            new Plan
            {
                Code = "professional",
                Name = "Profissional",
                Description = "Para quem envia mais de 15 orçamentos por mês: orçamentos ilimitados e mais mensagens escritas pela IA.",
                Badge = "Mais escolhido",
                MonthlyPrice = 44.90m,
                SemiannualDiscountPercent = 12,
                AnnualDiscountPercent = 18,
                MonthlyAiMessages = 100,
                SortOrder = 2,
                MessageModelId = ConfigurationSeed.DefaultModelId,
                UpdatedAt = ConfigurationSeed.SeededAt
            },
            new Plan
            {
                Code = "agent",
                Name = "Agente",
                Description = "A IA atende seus clientes no WhatsApp da empresa, responde automaticamente e envia orçamentos com os preços do seu catálogo.",
                Badge = "Mais completo",
                MonthlyPrice = 79.90m,
                SemiannualDiscountPercent = 12,
                AnnualDiscountPercent = 18,
                MonthlyAiMessages = 200,
                MonthlyAgentConversations = 150,
                MonthlyWhatsAppMessages = 950,
                IncludesAgent = true,
                SortOrder = 3,
                MessageModelId = ConfigurationSeed.DefaultModelId,
                AgentModelId = ConfigurationSeed.DefaultModelId,
                UpdatedAt = ConfigurationSeed.SeededAt
            });
        b.Entity<PlatformSettings>().HasData(new PlatformSettings
        {
            QuoteMessagePrompt = ConfigurationSeed.QuoteMessagePrompt,
            AgentPrompt = ConfigurationSeed.AgentPrompt,
            HandoffMessage = ConfigurationSeed.HandoffMessage,
            AgentQuietSeconds = 3,
            AgentBurstWaitSeconds = 12,
            AgentHistorySize = 20,
            AgentCatalogSize = 200,
            AgentMaxAttempts = 3,
            AgentMaxQuotesPerDay = 5,
            AgentKnowledgeEntries = 40,
            UsdToBrl = 5.15m,
            UpdatedAt = ConfigurationSeed.SeededAt
        });
    }
    private void ConfigureBilling(ModelBuilder b)
    {
        ConfigureTenant<BillingCheckout>(b);
        ConfigureTenant<BillingPayment>(b);
        b.Entity<BillingCheckout>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<BillingPayment>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<BillingCheckout>().Property(x => x.PlanCode).HasMaxLength(30);
        b.Entity<BillingCheckout>().Property(x => x.Method).HasConversion<string>().HasMaxLength(10);
        b.Entity<BillingCheckout>().Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Entity<BillingCheckout>().Property(x => x.ProviderCheckoutId).HasMaxLength(100);
        b.Entity<BillingCheckout>().Property(x => x.CheckoutUrl).HasMaxLength(300);
        b.Entity<BillingCheckout>().Property(x => x.ProviderSubscriptionId).HasMaxLength(100);
        b.Entity<BillingCheckout>().Property(x => x.ProviderCustomerId).HasMaxLength(100);
        // Serializes concurrent webhooks and returns for the same checkout.
        b.Entity<BillingCheckout>().Property(x => x.UpdatedAt).IsConcurrencyToken();
        b.Entity<BillingCheckout>().HasIndex(x => x.ProviderCheckoutId).IsUnique();
        b.Entity<BillingCheckout>().HasIndex(x => x.ProviderSubscriptionId);
        b.Entity<BillingPayment>().Property(x => x.ProviderPaymentId).HasMaxLength(100);
        b.Entity<BillingPayment>().Property(x => x.Status).HasMaxLength(40);
        b.Entity<BillingPayment>().HasIndex(x => x.ProviderPaymentId).IsUnique();
        b.Entity<BillingPayment>().HasOne<BillingCheckout>().WithMany().HasForeignKey(x => new { x.CheckoutId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ProcessedBillingWebhook>().HasKey(x => x.Id);
        b.Entity<ProcessedBillingWebhook>().Property(x => x.Id).HasMaxLength(100);
        b.Entity<ProcessedBillingWebhook>().Property(x => x.EventType).HasMaxLength(100);
    }
    private void ConfigureCrm(ModelBuilder b)
    {
        ConfigureTenant<Lead>(b);
        ConfigureTenant<LeadTaskHistory>(b);
        ConfigureTenant<Appointment>(b);
        ConfigureTenant<ConversationMessage>(b);
        ConfigureTenant<AppNotification>(b);
        b.Entity<Lead>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<LeadTaskHistory>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<Appointment>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<ConversationMessage>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<AppNotification>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);

        // CRM history belongs to the customer: removing the customer removes it. Quotes keep the customer from being deleted.
        b.Entity<Lead>().HasOne<Customer>().WithMany().HasForeignKey(x => new { x.CustomerId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Lead>().HasOne<Quote>().WithMany().HasForeignKey(x => new { x.QuoteId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Lead>().Property(x => x.Version).IsConcurrencyToken();
        b.Entity<Lead>().Property(x => x.Stage).HasConversion<string>().HasMaxLength(20);
        b.Entity<Lead>().Property(x => x.NextActionStatus).HasConversion<string>().HasMaxLength(20);
        b.Entity<Lead>().Property(x => x.Title).HasMaxLength(160);
        b.Entity<Lead>().Property(x => x.NextAction).HasMaxLength(240);
        b.Entity<Lead>().HasIndex(x => new { x.BusinessId, x.Stage });
        b.Entity<Lead>().HasIndex(x => new { x.BusinessId, x.CustomerId });
        b.Entity<LeadTaskHistory>().HasOne<Lead>().WithMany().HasForeignKey(x => new { x.LeadId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<LeadTaskHistory>().Property(x => x.Outcome).HasConversion<string>().HasMaxLength(20);
        b.Entity<LeadTaskHistory>().Property(x => x.Description).HasMaxLength(240);

        b.Entity<Appointment>().HasOne<Customer>().WithMany().HasForeignKey(x => new { x.CustomerId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Appointment>().Property(x => x.Version).IsConcurrencyToken();
        b.Entity<Appointment>().Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Entity<Appointment>().Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Entity<Appointment>().Property(x => x.Title).HasMaxLength(160);
        b.Entity<Appointment>().HasIndex(x => new { x.BusinessId, x.StartsAt });

        b.Entity<ConversationMessage>().HasOne<Customer>().WithMany().HasForeignKey(x => new { x.CustomerId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ConversationMessage>().HasOne<Quote>().WithMany().HasForeignKey(x => new { x.QuoteId, x.BusinessId })
            .HasPrincipalKey(x => new { x.Id, x.BusinessId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ConversationMessage>().Property(x => x.Direction).HasConversion<string>().HasMaxLength(20);
        b.Entity<ConversationMessage>().Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
        b.Entity<ConversationMessage>().HasIndex(x => new { x.BusinessId, x.CustomerId, x.OccurredAt });

        b.Entity<AppNotification>().Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.Entity<AppNotification>().Property(x => x.Title).HasMaxLength(160);
        b.Entity<AppNotification>().Property(x => x.Message).HasMaxLength(500);
        b.Entity<AppNotification>().Property(x => x.Link).HasMaxLength(240);
        b.Entity<AppNotification>().Property(x => x.DedupKey).HasMaxLength(120);
        b.Entity<AppNotification>().HasIndex(x => new { x.BusinessId, x.DedupKey }).IsUnique();
        b.Entity<AppNotification>().HasIndex(x => new { x.BusinessId, x.IsRead });
    }
    private static void ConfigureTenant<T>(ModelBuilder b) where T : TenantEntity
    {
        b.Entity<T>().HasIndex(x => new { x.BusinessId, x.CreatedAt });
        b.Entity<T>().HasAlternateKey(x => new { x.Id, x.BusinessId });
        b.Entity<T>().HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateTenantWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateTenantWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
    private void ValidateTenantWrites()
    {
        foreach (var entry in ChangeTracker.Entries<Quote>().Where(x => x.State == EntityState.Modified)) entry.Entity.Version = Guid.NewGuid();
        foreach (var entry in ChangeTracker.Entries<Charge>().Where(x => x.State == EntityState.Modified)) entry.Entity.Version = Guid.NewGuid();
        foreach (var entry in ChangeTracker.Entries<Lead>().Where(x => x.State == EntityState.Modified)) entry.Entity.Version = Guid.NewGuid();
        foreach (var entry in ChangeTracker.Entries<Appointment>().Where(x => x.State == EntityState.Modified)) entry.Entity.Version = Guid.NewGuid();
        foreach (var entry in ChangeTracker.Entries<TenantEntity>().Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (tenant.BusinessId is not Guid id || entry.Entity.BusinessId != id ||
                entry.State != EntityState.Added && entry.OriginalValues.GetValue<Guid>(nameof(TenantEntity.BusinessId)) != id)
                throw new UnauthorizedAccessException("Acesso a outra empresa não permitido.");
        }
        foreach (var entry in ChangeTracker.Entries<Business>().Where(x => x.State is EntityState.Modified or EntityState.Deleted))
            if (entry.Entity.Id != tenant.BusinessId) throw new UnauthorizedAccessException();

    }
}
