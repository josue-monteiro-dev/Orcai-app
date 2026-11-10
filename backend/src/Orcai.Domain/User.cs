namespace Orcai.Domain;

public sealed class User : Entity
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string? GoogleSubject { get; set; }
    public bool IsAdmin { get; set; }
    public DateTime? BlockedAt { get; set; }
    /// <summary>Authenticator secret, encrypted. Filled during setup; the factor only applies once TotpEnabledAt is set.</summary>
    public string? TotpSecret { get; set; }
    public DateTime? TotpEnabledAt { get; set; }
    public long? TotpLastStep { get; set; }
    /// <summary>Comma-separated hashes of the unused recovery codes.</summary>
    public string? TotpRecoveryCodes { get; set; }
}