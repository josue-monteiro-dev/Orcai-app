using Orcai.Api.Utils;
using Orcai.Application;
namespace Orcai.Api;

public static class AuthSecurityEndpoints
{
    public static void MapAuthSecurity(this WebApplication app)
    {
        app.MapPost("/api/auth/forgot-password", async (ForgotPasswordRequest request, IPasswordResetService service, INotificationContext notifications, CancellationToken ct) => (await service.Forgot(request, ct)).ToHttpResult(notifications)).RequireRateLimiting("auth");
        app.MapPost("/api/auth/reset-password", async (ResetPasswordRequest request, IPasswordResetService service, INotificationContext notifications, CancellationToken ct) => (await service.Reset(request, ct)).ToHttpResult(notifications)).RequireRateLimiting("auth");

        var mfa = app.MapGroup("/api/auth/mfa").RequireAuthorization().RequireRateLimiting("auth");
        mfa.MapGet("", async (IMfaService service, INotificationContext notifications, CancellationToken ct) => (await service.Status(ct)).ToHttpResult(notifications));
        mfa.MapPost("setup", async (IMfaService service, INotificationContext notifications, CancellationToken ct) => (await service.Setup(ct)).ToHttpResult(notifications));
        mfa.MapPost("enable", async (MfaCodeRequest request, IMfaService service, INotificationContext notifications, CancellationToken ct) => (await service.Enable(request, ct)).ToHttpResult(notifications));
        mfa.MapPost("disable", async (MfaCodeRequest request, IMfaService service, INotificationContext notifications, CancellationToken ct) => (await service.Disable(request, ct)).ToHttpResult(notifications));

        app.MapGet("/api/public/legal/{code}", async (string code, ILegalService service, INotificationContext notifications, CancellationToken ct) => (await service.Get(code, ct)).ToHttpResult(notifications)).RequireRateLimiting("public");
        app.MapPut("/api/admin/legal/{code}", async (string code, LegalDocumentRequest request, ILegalService service, INotificationContext notifications, CancellationToken ct) => (await service.Publish(code, request, ct)).ToHttpResult(notifications)).RequireAuthorization("Admin");
    }
}
