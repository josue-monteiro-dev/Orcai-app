namespace Orcai.Domain;

public sealed class Customer : TenantEntity
{
    public string Name { get; set; } = "";
    public string? Document { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? WhatsApp { get; set; }
    public string? Address { get; set; }
    public string? Notes { get; set; }
    /// <summary>Only in the platform admin's business: the business of the platform this customer stands for.</summary>
    public Guid? PlatformBusinessId { get; set; }
}