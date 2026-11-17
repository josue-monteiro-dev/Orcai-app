namespace Orcai.Domain;

public enum BillingMethod { Card, Pix }
public enum BillingCheckoutStatus { Creating, Pending, Paid, Cancelled, Expired, Failed }

/// <summary>
/// One hosted Asaas checkout for a month or a year. Card starts a recurrence of that period (later charges arrive by
/// webhook under the same subscription); Pix pays a single period and is renewed with a new checkout.
/// </summary>
public sealed class BillingCheckout : TenantEntity
{
    public string PlanCode { get; set; } = "";
    public BillingMethod Method { get; set; }
    /// <summary>Plan price frozen at the moment of purchase: later price edits do not change this contract.</summary>
    public decimal Amount { get; set; }
    /// <summary>Months each charge covers: 1 (monthly), 6 (semiannual) or 12 (annual), the longer ones with the plan's discount.</summary>
    public int Months { get; set; } = 1;
    public BillingCheckoutStatus Status { get; set; } = BillingCheckoutStatus.Creating;
    public string? ProviderCheckoutId { get; set; }
    public string? CheckoutUrl { get; set; }
    public string? ProviderSubscriptionId { get; set; }
    public string? ProviderCustomerId { get; set; }
    /// <summary>Pix only: the period paid starts here (the end of the current paid period, or the purchase).</summary>
    public DateTime CycleStartsAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A charge confirmed by the Asaas API. Each confirmed one grants the checkout's period of access.</summary>
public sealed class BillingPayment : TenantEntity
{
    public string ProviderPaymentId { get; set; } = "";
    public Guid CheckoutId { get; set; }
    public string Status { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime CoverageStartsAt { get; set; }
    public DateTime CoverageEndsAt { get; set; }

    public bool IsPaid => Status is "CONFIRMED" or "RECEIVED" or "RECEIVED_IN_CASH";
}

/// <summary>Asaas delivers each event at least once; the id makes a retry a no-op.</summary>
public sealed class ProcessedBillingWebhook
{
    public string Id { get; set; } = "";
    public string EventType { get; set; } = "";
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
}

public static class BillingRules
{
    public const int TrialDays = 7;
    /// <summary>Card retries and Pix compensation can land a few days after the due date.</summary>
    public const int GraceDays = 3;
    /// <summary>A Pix month can be paid ahead only this close to the end of the current one.</summary>
    public const int PixRenewalWindowDays = 7;
    public const int SemiannualMonths = 6;
    public const int AnnualMonths = 12;

    /// <summary>Months one charge covers for a period chosen at checkout: "monthly" (or none), "semiannual" or "annual".</summary>
    public static int? MonthsFor(string? period) => period switch
    {
        null or "monthly" => 1,
        "semiannual" => SemiannualMonths,
        "annual" => AnnualMonths,
        _ => null
    };

    /// <summary>Asaas subscription cycle for a card recurrence of <paramref name="months"/>.</summary>
    public static string AsaasCycle(int months) => months switch
    {
        AnnualMonths => "YEARLY",
        SemiannualMonths => "SEMIANNUALLY",
        _ => "MONTHLY"
    };
    /// <summary>Right of withdrawal (CDC art. 49): a purchase made online can be undone, with a full refund, within 7 days.</summary>
    public const int WithdrawalDays = 7;

    /// <summary>
    /// Last moment to withdraw from a purchase paid on <paramref name="paidAt"/> (midnight in Brasília): the end of the
    /// seventh day after it, so a purchase made on the 1st can be undone until the end of the 8th.
    /// </summary>
    public static DateTime WithdrawalDeadline(DateTime paidAt) => paidAt.AddDays(WithdrawalDays + 1);
    /// <summary>Asaas does not accept charges below this value.</summary>
    public const decimal MinimumAmount = 5m;

    /// <summary>
    /// Last moment the business may create and send. Null means no limit: accounts created before the trial existed,
    /// or released by an admin. Anything else is the later of the trial end and the paid period plus the grace days.
    /// </summary>
    public static DateTime? AccessUntil(DateTime? trialEndsAt, DateTime? paidThrough, DateTime? bonusUntil = null)
    {
        if (trialEndsAt is not { } trial) return null;
        var paid = paidThrough?.AddDays(GraceDays);
        var until = paid > trial ? paid.Value : trial;
        // Months earned by referrals are free access: they count as they are, without grace days.
        return bonusUntil > until ? bonusUntil.Value : until;
    }

    public static bool HasAccess(Business business, DateTime now) =>
        AccessUntil(business.TrialEndsAt, business.PaidThrough, business.BonusUntil) is not { } until || until > now;
}
