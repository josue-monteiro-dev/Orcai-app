namespace Orcai.Domain;

public enum ChargeStatus { Pending, Paid, Overdue, Cancelled }
public enum PaymentMethod { Pix, Cash, BankTransfer, CreditCard, Other }

public sealed class Charge : TenantEntity
{
    public Guid Version { get; set; } = Guid.NewGuid();
    public Guid QuoteId { get; set; }
    public Guid CustomerId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly DueDate { get; set; }
    public ChargeStatus Status { get; set; } = ChargeStatus.Pending;
    public PaymentMethod? PaymentMethod { get; set; }
    public DateTime? PaidAt { get; set; }
}