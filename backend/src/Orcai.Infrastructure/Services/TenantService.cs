using Microsoft.EntityFrameworkCore;
using Orcai.Domain;
using Microsoft.Extensions.Caching.Hybrid;
using Orcai.Application;
namespace Orcai.Infrastructure.Services;

public sealed class TenantService(IApplicationDbContext db, HybridCache cache) : ITenantService
{
    /// <summary>Runs on every authenticated request, so it is the most repeated read in the API.</summary>
    public async Task<UserAccess> Access(Guid user, CancellationToken ct) =>
        await cache.GetOrCreateAsync(CacheEntries.UserAccess(user), async token =>
        {
            var account = await db.Users.Where(x => x.Id == user).Select(x => new { Blocked = x.BlockedAt != null, x.IsAdmin }).SingleOrDefaultAsync(token);
            var business = await db.Businesses.IgnoreQueryFilters().Where(x => x.OwnerId == user)
                .Select(x => new { x.Id, x.TrialEndsAt, x.PaidThrough, x.BonusUntil }).SingleOrDefaultAsync(token);
            // Platform admins are never limited; the expiry itself is compared on each request, so it applies without a cache refresh.
            var until = business == null || account?.IsAdmin == true ? null : BillingRules.AccessUntil(business.TrialEndsAt, business.PaidThrough, business.BonusUntil);
            return new UserAccess(account?.Blocked ?? false, business?.Id, until);
        }, CacheEntries.Access, cancellationToken: ct);
}
