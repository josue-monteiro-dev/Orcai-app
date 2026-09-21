using Orcai.Application;
namespace Orcai.Api;

public static class AccountEndpoints
{
    public static void MapAccounts(this WebApplication app)
    {
        app.MapPost("/api/auth/register", async (RegisterRequest request, IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.Register(request, ct)).ToHttpResult(notifications)).RequireRateLimiting("auth");

        app.MapPost("/api/auth/login", async (LoginRequest request, IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.Login(request, ct)).ToHttpResult(notifications)).RequireRateLimiting("auth");

        var business = app.MapGroup("/api/business").RequireAuthorization();
        business.MapGet("", async (IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.GetBusiness(ct)).ToHttpResult(notifications));
        business.MapPut("", async (UpdateBusinessRequest request, IAccountService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateBusiness(request, ct)).ToHttpResult(notifications));

    }
}
