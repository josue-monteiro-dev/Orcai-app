namespace Orcai.Domain;

public enum AppNotificationType { QuoteViewed, QuoteApproved, QuoteRejected, QuoteExpiring, ChargeOverdue, TaskDue, AppointmentSoon, WhatsAppMessage, AgentHandoff, SubscriptionPaymentFailed, ReferralReward }

/// <summary>In-app message for the business owner. Not to be confused with validation notifications in INotificationContext.</summary>
public sealed class AppNotification : TenantEntity
{
    public AppNotificationType Type { get; set; }
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string? Link { get; set; }
    public bool IsRead { get; set; }
    /// <summary>Identifies alerts created by the sweep so that each fires once. Null for one-off events.</summary>
    public string? DedupKey { get; set; }
}
