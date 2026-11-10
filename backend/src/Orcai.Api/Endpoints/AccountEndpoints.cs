using Orcai.Api.Utils;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
namespace Orcai.Api;

public static class AccountEndpoints
{
    public static void MapAccounts(this WebApplication app)
    {
        app.MapPost("/api/auth/register", async (HttpContext http, RegisterRequest request, IAccountService service, INotificationContext notifications, CancellationToken ct) => WriteAuthCookie(http, await service.Register(request, ct), notifications)).RequireRateLimiting("auth");

        app.MapPost("/api/auth/login", async (HttpContext http, LoginRequest request, IAccountService service, INotificationContext notifications, CancellationToken ct) => WriteAuthCookie(http, await service.Login(request, ct), notifications)).RequireRateLimiting("auth");
        app.MapPost("/api/auth/google/signin", async (HttpContext http, GoogleSignInRequest request, IAccountService service, INotificationContext notifications, CancellationToken ct) => WriteAuthCookie(http, await service.GoogleSignIn(request, ct), notifications)).RequireRateLimiting("auth");
        app.MapPost("/api/auth/google/signup", async (HttpContext http, GoogleSignUpRequest request, IAccountService service, INotificationContext notifications, CancellationToken ct) => WriteAuthCookie(http, await service.GoogleSignUp(request, ct), notifications)).RequireRateLimiting("auth");

        app.MapPost("/api/auth/refresh", async (HttpContext http, IAccountService service, INotificationContext notifications, CancellationToken ct) => WriteAuthCookie(http, await service.Refresh(http.Request.Cookies[RefreshCookie] ?? "", ct), notifications)).RequireRateLimiting("session");
        app.MapPost("/api/auth/logout", async (HttpContext http, IAccountService service, INotificationContext notifications, CancellationToken ct) =>
        {
            var result = await service.Logout(http.Request.Cookies[RefreshCookie] ?? "", ct);
            http.Response.Cookies.Delete(RefreshCookie, CookieOptions(http));
            return result.ToHttpResult(notifications);
        }).RequireRateLimiting("auth");

        var business = app.MapGroup("/api/business").RequireAuthorization();
        business.MapGet("", async (IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.GetBusiness(ct)).ToHttpResult(notifications));
        // First-steps guide: opens once per account, on any device.
        business.MapGet("/onboarding-guide", async (IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.OnboardingGuide(ct)).ToHttpResult(notifications));
        business.MapPut("/onboarding-guide", async (IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.MarkOnboardingGuideSeen(ct)).ToHttpResult(notifications));
        // Multipart upload from the app, signed in with a bearer token (no cookie, so no form forgery to guard against).
        business.MapPut("/logo", async (IFormFile? file, IAccountService service, INotificationContext notifications, CancellationToken ct) =>
        {
            if (file is null || file.Length == 0) return Results.Problem("Escolha uma imagem PNG ou JPEG.", statusCode: StatusCodes.Status400BadRequest);
            if (file.Length > Orcai.Domain.BusinessLogo.MaxBytes) return Results.Problem("O logo deve ter no máximo 1 MB.", statusCode: StatusCodes.Status400BadRequest);
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            var data = buffer.ToArray();
            if (SafeLogo.UploadType(data) is not { } type)
                return Results.Problem("Use uma imagem PNG ou JPEG de até 1 MB e até 4096 × 4096 pixels.", statusCode: StatusCodes.Status400BadRequest);
            return (await service.SetLogo(data, type, ct)).ToHttpResult(notifications);
        }).DisableAntiforgery().WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(Orcai.Domain.BusinessLogo.MaxBytes + 64 * 1024));
        business.MapDelete("/logo", async (IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.RemoveLogo(ct)).ToHttpResult(notifications));

        // Shown on quotes, the public quote page and the PDF. The address carries a version, so it can be cached for good.
        app.MapGet("/api/public/logos/{businessId:guid}", async (Guid businessId, HttpContext http, IApplicationDbContext db, CancellationToken ct) =>
        {
            var logo = await db.BusinessLogos.IgnoreQueryFilters().AsNoTracking().Where(x => x.BusinessId == businessId)
                .Select(x => new { x.Data, x.ContentType }).SingleOrDefaultAsync(ct);
            if (logo is null) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            http.Response.Headers["Content-Security-Policy"] = "default-src 'none'";
            return Results.File(logo.Data, logo.ContentType);
        }).RequireRateLimiting("public");
        business.MapPut("", async (UpdateBusinessRequest request, IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateBusiness(request, ct)).ToHttpResult(notifications));

    }

    private const string RefreshCookie = "orcai_refresh";

    private static IResult WriteAuthCookie(HttpContext http, ServiceResult result, INotificationContext notifications)
    {
        if (result.Value is AuthSession session)
        {
            http.Response.Cookies.Append(RefreshCookie, session.RefreshToken, CookieOptions(http));
            result = result with { Value = session.Response };
        }
        return result.ToHttpResult(notifications);
    }

    private static CookieOptions CookieOptions(HttpContext http) => new()
    {
        HttpOnly = true,
        // In production the browser only ever talks HTTPS, whatever a proxy reports.
        Secure = http.Request.IsHttps || http.RequestServices.GetRequiredService<IHostEnvironment>().IsProduction(),
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        MaxAge = TimeSpan.FromDays(30)
    };
}
