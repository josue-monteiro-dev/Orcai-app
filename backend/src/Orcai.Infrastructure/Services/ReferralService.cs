using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public interface IReferralService
{
    /// <summary>The business's referral code (created on first use), how many it referred and the free months earned.</summary>
    Task<ServiceResult> Overview(CancellationToken ct);
}

public sealed class ReferralService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications) : ServiceBase(notifications), IReferralService
{
    public Task<ServiceResult> Overview(CancellationToken ct) => Execute(async () =>
        {
            if (tenant.BusinessId is not Guid id) return Forbid();
            var business = await db.Businesses.SingleAsync(ct);
            if (business.ReferralCode == null)
            {
                business.ReferralCode = Referrals.NewCode();
                await db.SaveChangesAsync(ct);
            }
            var referred = db.Businesses.IgnoreQueryFilters().Where(x => x.ReferredByBusinessId == id);
            return Ok(new
            {
                Code = business.ReferralCode,
                Referred = await referred.CountAsync(ct),
                Rewarded = await referred.CountAsync(x => x.ReferralRewardedAt != null, ct),
                business.BonusUntil,
                Referrals.RewardMonths,
                BillingRules.WithdrawalDays
            });
        });
}
