using Orcai.Api.Utils;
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

        app.MapPost("/api/auth/refresh", async (HttpContext http, IAccountService service, INotificationContext notifications, CancellationToken ct) => WriteAuthCookie(http, await service.Refresh(http.Request.Cookies[RefreshCookie] ?? "", ct), notifications)).RequireRateLimiting("auth");
        app.MapPost("/api/auth/logout", async (HttpContext http, IAccountService service, INotificationContext notifications, CancellationToken ct) =>
        {
            var result = await service.Logout(http.Request.Cookies[RefreshCookie] ?? "", ct);
            http.Response.Cookies.Delete(RefreshCookie, CookieOptions(http));
            return result.ToHttpResult(notifications);
        }).RequireRateLimiting("auth");

        var business = app.MapGroup("/api/business").RequireAuthorization();
        business.MapGet("", async (IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.GetBusiness(ct)).ToHttpResult(notifications));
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
