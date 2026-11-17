using System.Globalization;
using System.Text.RegularExpressions;
namespace Orcai.Domain;

public enum AiFeature { QuoteMessage, Agent }

/// <summary>One model call, with the cost frozen at the price configured at that moment. Feeds quotas and cost per plan.</summary>
public sealed class AiUsageRecord : TenantEntity
{
    public AiFeature Feature { get; set; }
    public string Model { get; set; } = "";
    public int InputTokens { get; set; }
    public int CachedInputTokens { get; set; }
    public int OutputTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public Guid? CustomerId { get; set; }
}

/// <summary>
/// Quotes a business created in one month (Brasília), for the plan's monthly limit. It only grows: deleting a draft
/// does not give the quota back.
/// </summary>
public sealed class QuoteMonthlyUsage : TenantEntity
{
    /// <summary>First day of the month.</summary>
    public DateOnly Month { get; set; }
    public int Created { get; set; }
}

/// <summary>The business's own WhatsApp Cloud API number. Sending stops inside Meta's monthly free tier, so nothing is billed.</summary>
public sealed class WhatsAppConnection : TenantEntity
{
    public string PhoneNumberId { get; set; } = "";
    public string? DisplayPhone { get; set; }
    public string EncryptedToken { get; set; } = "";
    public bool AgentEnabled { get; set; }
    public string? AgentInstructions { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>WhatsApp state of one customer's conversation. The lease keeps each conversation with a single worker.</summary>
public sealed class ConversationState : TenantEntity
{
    public Guid CustomerId { get; set; }
    public string? WaId { get; set; }
    public bool AgentPaused { get; set; }
    public string? PauseReason { get; set; }
    public DateTime? LastInboundAt { get; set; }
    public DateTime? LeaseUntil { get; set; }
}

public static class AiGuards
{
    private static readonly Regex Amount = new(@"R\$\s*(\d[\d.]*(?:,\d{1,2})?)", RegexOptions.Compiled);

    /// <summary>Model text reaches customers: every R$ amount in it must be one the system supplied.</summary>
    public static bool OnlyKnownAmounts(string text, IEnumerable<decimal> allowed)
    {
        var known = allowed.Select(x => decimal.Round(x, 2)).ToHashSet();
        foreach (Match match in Amount.Matches(text))
        {
            var raw = match.Groups[1].Value.TrimEnd('.').Replace(".", "").Replace(',', '.');
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || !known.Contains(decimal.Round(value, 2)))
                return false;
        }
        return true;
    }
}

public static class PhoneNumbers
{
    public static string Digits(string? phone) => new((phone ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>Compares numbers ignoring the country code 55 and the Brazilian mobile ninth digit, which Meta's ids may omit.</summary>
    public static bool Same(string? first, string? second)
    {
        var a = Canonical(first);
        return a.Length > 0 && a == Canonical(second);
    }

    private static string Canonical(string? phone)
    {
        var digits = Digits(phone);
        if (digits.Length is 12 or 13 && digits.StartsWith("55")) digits = digits[2..];
        return digits.Length == 11 && digits[2] == '9' ? digits[..2] + digits[3..] : digits;
    }
}
