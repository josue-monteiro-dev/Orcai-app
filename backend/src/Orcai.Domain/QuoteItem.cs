namespace Orcai.Domain;

public sealed class QuoteItem : TenantEntity
{
    public Guid QuoteId { get; set; }
    public Guid? ProductServiceId { get; set; }
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
}