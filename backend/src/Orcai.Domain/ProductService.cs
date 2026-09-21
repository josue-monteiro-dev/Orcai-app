namespace Orcai.Domain;

public sealed class ProductService : TenantEntity
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Unit { get; set; } = "un";
    public decimal UnitPrice { get; set; }
    public bool Active { get; set; } = true;
}