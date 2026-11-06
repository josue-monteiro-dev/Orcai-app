namespace Orcai.Domain;

public enum MessageDirection { Outbound, Inbound, Note, Event }
public enum MessageChannel { WhatsApp, Phone, Email, InPerson, Other, System }
public enum AgentMessageStatus { None, Pending, Done, Failed }

/// <summary>Entry in the customer's history: logged by the user, created by quote events, or exchanged on WhatsApp in the Agent plan.</summary>
public sealed class ConversationMessage : TenantEntity
{
    public Guid CustomerId { get; set; }
    public MessageDirection Direction { get; set; }
    public MessageChannel Channel { get; set; } = MessageChannel.Other;
    public string Text { get; set; } = "";
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    /// <summary>Set only for events of sent quotes, which cannot be deleted.</summary>
    public Guid? QuoteId { get; set; }
    /// <summary>Meta message id. Unique per business, so redelivered webhooks are ignored.</summary>
    public string? ExternalId { get; set; }
    /// <summary>Written by the AI agent rather than by a person.</summary>
    public bool IsAgent { get; set; }
    public AgentMessageStatus AgentStatus { get; set; } = AgentMessageStatus.None;
    public int AgentAttempts { get; set; }
    public DateTime? AgentRetryAt { get; set; }
    /// <summary>Reply already composed for this message; a retry resends it instead of calling the model or quoting again.</summary>
    public string? PreparedReply { get; set; }
}
