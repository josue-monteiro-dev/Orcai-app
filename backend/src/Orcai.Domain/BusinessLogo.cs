namespace Orcai.Domain;

/// <summary>Logo uploaded by the business (PNG or JPEG, up to 1 MB). Kept apart from <see cref="Business"/> so its bytes load only when shown.</summary>
public sealed class BusinessLogo : TenantEntity
{
    public const int MaxBytes = 1024 * 1024;
    public byte[] Data { get; set; } = [];
    public string ContentType { get; set; } = "";
}
