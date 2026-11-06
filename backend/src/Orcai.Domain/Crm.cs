namespace Orcai.Domain;

public enum LeadStage { New, Contacted, Qualified, Proposal, Won, Lost }
public enum LeadTaskStatus { None, Open, Completed }
public enum LeadTaskOutcome { Completed, Cancelled, Replaced }

/// <summary>Commercial opportunity with a customer, from first contact to won or lost.</summary>
public sealed class Lead : TenantEntity
{
    public Guid Version { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public string Title { get; set; } = "";
    public LeadStage Stage { get; set; } = LeadStage.New;
    public decimal? EstimatedValue { get; set; }
    public string? Source { get; set; }
    public string? Notes { get; set; }
    public string? LostReason { get; set; }
    public string? NextAction { get; set; }
    public DateTime? NextActionDueAt { get; set; }
    public LeadTaskStatus NextActionStatus { get; set; } = LeadTaskStatus.None;
    public DateTime? NextActionCompletedAt { get; set; }
    /// <summary>Set only when a quote is sent. Sent quotes cannot be deleted, so this reference stays valid.</summary>
    public Guid? QuoteId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Snapshot of a next action when it is completed, cancelled or replaced.</summary>
public sealed class LeadTaskHistory : TenantEntity
{
    public Guid LeadId { get; set; }
    public string Description { get; set; } = "";
    public DateTime? DueAt { get; set; }
    public LeadTaskOutcome Outcome { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}

public static class LeadRules
{
    public const int HotThreshold = 70;
    public static bool IsOpen(LeadStage stage) => stage is not (LeadStage.Won or LeadStage.Lost);

    /// <param name="engaged">The linked quote was viewed by the customer or there is an upcoming appointment.</param>
    public static int Score(LeadStage stage, bool hasValue, bool hasOpenAction, bool engaged)
    {
        var points = stage switch
        {
            LeadStage.New => 10,
            LeadStage.Contacted => 25,
            LeadStage.Qualified => 45,
            LeadStage.Proposal => 60,
            _ => 0
        };
        if (points == 0) return 0; // Closed opportunities need no prioritisation.
        return Math.Min(100, points + (hasValue ? 10 : 0) + (hasOpenAction ? 5 : 0) + (engaged ? 20 : 0));
    }

    /// <summary>Applies a new next action, recording the previous open one. Returns the snapshot to persist, if any.</summary>
    public static LeadTaskHistory? ApplyTask(Lead lead, string? description, DateTime? dueAt, LeadTaskStatus status, DateTime now)
    {
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (status == LeadTaskStatus.None) { description = null; dueAt = null; }
        else if (description == null) throw new BusinessRuleException("Descreva a próxima ação.");
        var changed = lead.NextActionStatus == LeadTaskStatus.Open
            && (status != LeadTaskStatus.Open || lead.NextAction != description || lead.NextActionDueAt != dueAt);
        var history = changed && lead.NextAction != null
            ? new LeadTaskHistory
            {
                BusinessId = lead.BusinessId,
                LeadId = lead.Id,
                Description = lead.NextAction,
                DueAt = lead.NextActionDueAt,
                Outcome = status switch
                {
                    LeadTaskStatus.Completed => LeadTaskOutcome.Completed,
                    LeadTaskStatus.None => LeadTaskOutcome.Cancelled,
                    _ => LeadTaskOutcome.Replaced
                },
                OccurredAt = now
            }
            : null;
        lead.NextAction = description;
        lead.NextActionDueAt = dueAt;
        lead.NextActionStatus = status;
        lead.NextActionCompletedAt = status == LeadTaskStatus.Completed ? now : null;
        lead.UpdatedAt = now;
        return history;
    }
}
