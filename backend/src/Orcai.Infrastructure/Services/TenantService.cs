using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Orcai.Application;
namespace Orcai.Infrastructure.Services;

public sealed class TenantService(IApplicationDbContext db, HybridCache cache) : ITenantService
{
    /// <summary>Runs on every authenticated request, so it is the most repeated read in the API.</summary>
    public async Task<UserAccess> Access(Guid user, CancellationToken ct) =>
        await cache.GetOrCreateAsync(CacheEntries.UserAccess(user), async token =>
        {
            var blocked = await db.Users.AnyAsync(x => x.Id == user && x.BlockedAt != null, token);
            var business = await db.Businesses.IgnoreQueryFilters().Where(x => x.OwnerId == user).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(token);
            return new UserAccess(blocked, business);
        }, CacheEntries.Access, cancellationToken: ct);
}
