namespace Orcai.Domain;

public sealed class Business : Entity
{
    public Guid OwnerId { get; set; }
    public string Name { get; set; } = "";
    public string? Document { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? WhatsApp { get; set; }
    public string? LogoUrl { get; set; }
    public string? Address { get; set; }
    public long NextQuoteNumber { get; set; } = 1;
    public string PlanCode { get; set; } = Plan.DefaultCode;
}