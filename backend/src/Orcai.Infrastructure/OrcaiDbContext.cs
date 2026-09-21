using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;

namespace Orcai.Infrastructure;

public sealed class OrcaiDbContext(DbContextOptions<OrcaiDbContext> options, ICurrentTenant tenant) : DbContext(options), IApplicationDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<ProductService> Products => Set<ProductService>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteItem> QuoteItems => Set<QuoteItem>();
    public DbSet<Charge> Charges => Set<Charge>();
    public void ClearTracking() => ChangeTracker.Clear();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().HasIndex(x => x.Email).IsUnique();
        b.Entity<User>().Property(x => x.Email).HasMaxLength(254);
        b.Entity<User>().Property(x => x.Name).HasMaxLength(160);
        b.Entity<Business>().HasIndex(x => x.OwnerId).IsUnique();
        b.Entity<Business>().HasOne<User>().WithOne().HasForeignKey<Business>(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Business>().Property(x => x.NextQuoteNumber).IsConcurrencyToken();
        b.Entity<Business>().HasQueryFilter(x => tenant.BusinessId != null && x.Id == tenant.BusinessId);
        ConfigureTenant<Customer>(b);
        ConfigureTenant<ProductService>(b);
        ConfigureTenant<Quote>(b);
        ConfigureTenant<QuoteItem>(b);
        ConfigureTenant<Charge>(b);
        b.Entity<Customer>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<ProductService>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<Quote>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<QuoteItem>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
        b.Entity<Charge>().HasQueryFilter(x => tenant.BusinessId != null && x.BusinessId == tenant.BusinessId);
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
        foreach (var entity in b.Model.GetEntityTypes())
        {
            foreach (var p in entity.GetProperties())
            {
                if (p.ClrType == typeof(decimal)) { p.SetPrecision(18); p.SetScale(p.Name == "Quantity" ? 4 : 2); }
                if (p.ClrType == typeof(string) && p.GetMaxLength() == null) p.SetMaxLength(2048);
            }
        }
        b.Entity<Quote>().Property(x => x.Status).HasConversion<string>();
        b.Entity<Charge>().Property(x => x.Status).HasConversion<string>();
        b.Entity<Charge>().Property(x => x.PaymentMethod).HasConversion<string>();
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
