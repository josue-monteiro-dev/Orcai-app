using Microsoft.EntityFrameworkCore;
using Orcai.Application;
namespace Orcai.Infrastructure.Services;

public sealed class TenantService(IApplicationDbContext db) : ITenantService
{
    public Task<Guid?> FindBusiness(Guid owner, CancellationToken ct) => db.Businesses.IgnoreQueryFilters().Where(x => x.OwnerId == owner).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
}
