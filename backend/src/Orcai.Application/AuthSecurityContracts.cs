using FluentValidation;

namespace Orcai.Application;

public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Token, string NewPassword);
public record MfaCodeRequest(string Code);
public record MfaStatusResponse(bool Enabled, bool Available, int RecoveryCodesLeft);
public record MfaSetupResponse(string Secret, string Uri);
public record MfaRecoveryCodesResponse(string[] Codes);
public record LegalDocumentResponse(string Text, int Version, DateTime? PublishedAt);
public record LegalDocumentRequest(string Text);

public interface IEmailSender { Task Send(string recipient, string subject, string body, CancellationToken ct); }

public interface IPasswordResetService
{
    Task<ServiceResult> Forgot(ForgotPasswordRequest request, CancellationToken ct);
    Task<ServiceResult> Reset(ResetPasswordRequest request, CancellationToken ct);
}

public interface IMfaService
{
    Task<ServiceResult> Status(CancellationToken ct);
    Task<ServiceResult> Setup(CancellationToken ct);
    Task<ServiceResult> Enable(MfaCodeRequest request, CancellationToken ct);
    Task<ServiceResult> Disable(MfaCodeRequest request, CancellationToken ct);
}

public interface ILegalService
{
    Task<ServiceResult> Get(string code, CancellationToken ct);
    Task<ServiceResult> Publish(string code, LegalDocumentRequest request, CancellationToken ct);
}

public sealed class ForgotPasswordValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordValidator() => RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
}

public sealed class ResetPasswordValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(12).MaximumLength(128);
    }
}
