namespace Orcai.Domain;

/// <summary>One-time link to choose a new password. Only the hash of the token is stored.</summary>
public sealed class PasswordResetToken : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
}

/// <summary>Text of a public legal page, written by the platform administrator.</summary>
public sealed class LegalDocument : Entity
{
    public const string Privacy = "privacy";
    public const string Terms = "terms";
    public static readonly string[] Codes = [Privacy, Terms];

    public string Code { get; set; } = "";
    public string Text { get; set; } = "";
    public int Version { get; set; }
    public DateTime? PublishedAt { get; set; }
}
