namespace Orcai.Domain;

public sealed class Business : Entity
{
    public Guid OwnerId { get; set; }
    public string Name { get; set; } = "";
    public string? Document { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? WhatsApp { get; set; }
    public string? LogoUrl { get; set; }
    public string? Address { get; set; }
    public long NextQuoteNumber { get; set; } = 1;
    public string PlanCode { get; set; } = Plan.DefaultCode;
    /// <summary>Null keeps the account without a time limit (see <see cref="BillingRules.AccessUntil"/>).</summary>
    public DateTime? TrialEndsAt { get; set; }
    /// <summary>End of the last month confirmed by Asaas.</summary>
    public DateTime? PaidThrough { get; set; }
    /// <summary>When the owner first saw the first-steps guide; null opens it on the next sign-in.</summary>
    public DateTime? OnboardingGuideSeenAt { get; set; }
    /// <summary>Set when a logo is uploaded (<see cref="BusinessLogo"/>); also versions its public address.</summary>
    public DateTime? LogoUploadedAt { get; set; }
    /// <summary>Trade chosen at sign-up (<see cref="BusinessSegments"/>), which seeded the starter catalog.</summary>
    public string? Segment { get; set; }
    /// <summary>Shared in the referral link and in the "made with Orçaí" footer of quotes.</summary>
    public string? ReferralCode { get; set; }
    public Guid? ReferredByBusinessId { get; set; }
    /// <summary>When the referrer got the free month for this business; set once.</summary>
    public DateTime? ReferralRewardedAt { get; set; }
    /// <summary>Free access earned by referrals, on top of the trial and the paid period.</summary>
    public DateTime? BonusUntil { get; set; }

    /// <summary>The uploaded logo, or the external HTTPS address of older accounts.</summary>
    public string? PublicLogoUrl => LogoUploadedAt is { } at ? $"/api/public/logos/{Id}?v={at.Ticks}" : LogoUrl;
}