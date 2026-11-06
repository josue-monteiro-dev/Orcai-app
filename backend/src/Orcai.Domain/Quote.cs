namespace Orcai.Domain;

public enum QuoteStatus { Draft, Sent, Viewed, Approved, Rejected, Expired, Cancelled }

public sealed class Quote : TenantEntity
{
    public Guid Version { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public string Number { get; set; } = "";
    public QuoteStatus Status { get; set; } = QuoteStatus.Draft;
    public DateOnly IssueDate { get; set; }
    public DateOnly ExpirationDate { get; set; }
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    public string? Notes { get; set; }
    public string PublicToken { get; set; } = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RespondedAt { get; set; }
    public List<QuoteItem> Items { get; set; } = [];
}