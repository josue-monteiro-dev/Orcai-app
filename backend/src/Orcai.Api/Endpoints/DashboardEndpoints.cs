using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;

public static class DashboardEndpoints
{
    public static void MapDashboard(this WebApplication app)
    {
        app.MapGet("/api/dashboard/summary", async (IDashboardService service, INotificationContext notifications, CancellationToken ct) => (await service.Summary(ct)).ToHttpResult(notifications)).RequireAuthorization();
    }
}
