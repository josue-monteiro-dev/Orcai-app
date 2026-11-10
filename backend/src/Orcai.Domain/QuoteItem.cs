namespace Orcai.Domain;

public sealed class QuoteItem : TenantEntity
{
    public Guid QuoteId { get; set; }
    /// <summary>Order chosen in the quote. Creation time can tie, because all items of a quote are created together.</summary>
    public int Position { get; set; }
    public Guid? ProductServiceId { get; set; }
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
}