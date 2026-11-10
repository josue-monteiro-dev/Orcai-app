using FluentValidation;

namespace Orcai.Application;

public interface ICurrentTenant { Guid? BusinessId { get; set; } }
/// <summary>Segment seeds a starter catalog (<see cref="BusinessSegments"/>); ReferralCode credits whoever shared the link.</summary>
public record RegisterRequest(string Name, string Email, string Password, string BusinessName, string? Segment = null, string? ReferralCode = null);
public record LoginRequest(string Email, string Password, string? TotpCode = null);
/// <summary>AccessUntil: after it the account becomes read-only until it pays. Null means no limit.</summary>
public record UserAccess(bool Blocked, Guid? BusinessId, DateTime? AccessUntil = null);
public record GoogleSignInRequest(string Credential);
public record GoogleSignUpRequest(string Credential, string BusinessName, string? Segment = null, string? ReferralCode = null);
public record GoogleIdentity(string Subject, string Email, string? Name);
public interface IGoogleTokenValidator { Task<GoogleIdentity?> Validate(string credential, CancellationToken ct); }
public record AuthResponse(string AccessToken, DateTime ExpiresAt, string Name, bool IsAdmin = false);
public record AuthSession(AuthResponse Response, string RefreshToken);
public record BusinessResponse(Guid Id, string Name, string? Document, string? Email, string? Phone, string? WhatsApp, string? LogoUrl, string? Address);
public record UpdateBusinessRequest(string Name, string? Document, string? Email, string? Phone, string? WhatsApp, string? LogoUrl, string? Address);
public sealed class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.BusinessName).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(12).MaximumLength(128);
    }
}
public sealed class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}
public sealed class BusinessValidator : AbstractValidator<UpdateBusinessRequest>
{
    public BusinessValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Document).MaximumLength(30);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(254).When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.WhatsApp).MaximumLength(30);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.LogoUrl).MaximumLength(2048).Must(value => string.IsNullOrEmpty(value) ||
            Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https")
            .WithMessage("Use uma URL HTTPS para o logo.");
    }
}
