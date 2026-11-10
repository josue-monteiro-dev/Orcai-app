namespace Orcai.Domain;

public enum PaymentAccountStatus { Pending, Approved, Rejected }

/// <summary>
/// The business's own Asaas subaccount, created under the platform account. Customers pay quotes through the platform's
/// hosted checkout and the net value goes to this wallet by split, so the money never sits with Orçaí.
/// </summary>
public sealed class PaymentAccount : TenantEntity
{
    public string ProviderAccountId { get; set; } = "";
    public string WalletId { get; set; } = "";
    /// <summary>The subaccount's API key, encrypted. Used only to read its approval status and document links.</summary>
    public string ApiKey { get; set; } = "";
    public PaymentAccountStatus Status { get; set; } = PaymentAccountStatus.Pending;
    public DateTime? CheckedAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public static class QuotePayments
{
    private const string Prefix = "quote-charge:";

    /// <summary>Ties an Asaas checkout and its payments to the charge of a quote. Never reused by plan purchases.</summary>
    public static string Reference(Guid chargeId) => Prefix + chargeId;

    public static Guid? ChargeId(string? reference) =>
        reference != null && reference.StartsWith(Prefix, StringComparison.Ordinal) && Guid.TryParse(reference[Prefix.Length..], out var id) ? id : null;

    /// <summary>The business's share of the net value (after Asaas fees): everything but the platform fee.</summary>
    public static decimal BusinessShare(decimal platformFeePercent) => decimal.Round(100m - Math.Clamp(platformFeePercent, 0m, 20m), 4);

    /// <summary>Only approved quotes with a total Asaas accepts can be paid online.</summary>
    public static bool CanPay(QuoteStatus status, decimal total) => status == QuoteStatus.Approved && total >= BillingRules.MinimumAmount;
}
