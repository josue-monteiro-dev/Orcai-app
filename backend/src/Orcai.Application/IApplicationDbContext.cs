using Microsoft.EntityFrameworkCore;
using Orcai.Domain;
namespace Orcai.Application;

// Persistence contract. Tenant filters and write guards remain in the EF implementation.
public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<Business> Businesses { get; }
    DbSet<Customer> Customers { get; }
    DbSet<ProductService> Products { get; }
    DbSet<Quote> Quotes { get; }
    DbSet<QuoteItem> QuoteItems { get; }
    DbSet<Charge> Charges { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    void ClearTracking();
}
