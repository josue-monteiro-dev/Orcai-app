using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;

public static class CrmEndpoints
{
    public static void MapCrm(this WebApplication app)
    {
        var group = app.MapGroup("/api/crm").RequireAuthorization();
        group.MapGet("/leads", async (string? search, LeadStage? stage, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.ListLeads(search, stage, ct)).ToHttpResult(notifications));
        group.MapGet("/summary", async (ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.Summary(ct)).ToHttpResult(notifications));
        group.MapPost("/leads", async (LeadRequest r, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.CreateLead(r, ct)).ToHttpResult(notifications));
        group.MapPut("/leads/{id:guid}", async (Guid id, LeadRequest r, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateLead(id, r, ct)).ToHttpResult(notifications));
        group.MapPost("/leads/{id:guid}/stage", async (Guid id, LeadStageRequest r, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.ChangeStage(id, r, ct)).ToHttpResult(notifications));
        group.MapPost("/leads/{id:guid}/task", async (Guid id, LeadTaskRequest r, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateTask(id, r, ct)).ToHttpResult(notifications));
        group.MapGet("/leads/{id:guid}/task-history", async (Guid id, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.TaskHistory(id, ct)).ToHttpResult(notifications));
        group.MapDelete("/leads/{id:guid}", async (Guid id, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.DeleteLead(id, ct)).ToHttpResult(notifications));
        group.MapGet("/customers", async (string? search, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.Customers(search, ct)).ToHttpResult(notifications));
        group.MapGet("/reactivation", async (string? category, ICrmService service, INotificationContext notifications, CancellationToken ct) => (await service.Reactivation(category, ct)).ToHttpResult(notifications));
    }

    public static void MapAgenda(this WebApplication app)
    {
        var group = app.MapGroup("/api/agenda").RequireAuthorization();
        group.MapGet("", async (DateTimeOffset? from, DateTimeOffset? to, Guid? customerId, IAgendaService service, INotificationContext notifications, CancellationToken ct) => (await service.List(from, to, customerId, ct)).ToHttpResult(notifications));
        group.MapPost("", async (AppointmentRequest r, IAgendaService service, INotificationContext notifications, CancellationToken ct) => (await service.Create(r, ct)).ToHttpResult(notifications));
        group.MapPut("/{id:guid}", async (Guid id, AppointmentRequest r, IAgendaService service, INotificationContext notifications, CancellationToken ct) => (await service.Update(id, r, ct)).ToHttpResult(notifications));
        group.MapPost("/{id:guid}/status", async (Guid id, AppointmentStatusRequest r, IAgendaService service, INotificationContext notifications, CancellationToken ct) => (await service.SetStatus(id, r, ct)).ToHttpResult(notifications));
        group.MapDelete("/{id:guid}", async (Guid id, IAgendaService service, INotificationContext notifications, CancellationToken ct) => (await service.Delete(id, ct)).ToHttpResult(notifications));
    }

    public static void MapConversations(this WebApplication app)
    {
        var group = app.MapGroup("/api/conversations").RequireAuthorization();
        group.MapGet("", async (string? search, string? filter, IConversationService service, INotificationContext notifications, CancellationToken ct) => (await service.List(search, filter, ct)).ToHttpResult(notifications));
        group.MapGet("/{customerId:guid}", async (Guid customerId, IConversationService service, INotificationContext notifications, CancellationToken ct) => (await service.Thread(customerId, ct)).ToHttpResult(notifications));
        group.MapPost("/{customerId:guid}/messages", async (Guid customerId, ConversationMessageRequest r, IConversationService service, INotificationContext notifications, CancellationToken ct) => (await service.AddMessage(customerId, r, ct)).ToHttpResult(notifications));
        group.MapDelete("/messages/{id:guid}", async (Guid id, IConversationService service, INotificationContext notifications, CancellationToken ct) => (await service.DeleteMessage(id, ct)).ToHttpResult(notifications));
    }

    public static void MapAppNotifications(this WebApplication app)
    {
        var group = app.MapGroup("/api/notifications").RequireAuthorization();
        group.MapGet("", async (bool? unreadOnly, int? page, int? pageSize, IAppNotificationService service, INotificationContext notifications, CancellationToken ct) => (await service.List(unreadOnly ?? false, page ?? 1, pageSize ?? 20, ct)).ToHttpResult(notifications));
        group.MapGet("/unread-count", async (IAppNotificationService service, INotificationContext notifications, CancellationToken ct) => (await service.UnreadCount(ct)).ToHttpResult(notifications));
        group.MapPut("/{id:guid}", async (Guid id, NotificationReadRequest r, IAppNotificationService service, INotificationContext notifications, CancellationToken ct) => (await service.SetRead(id, r, ct)).ToHttpResult(notifications));
        group.MapPost("/read-all", async (IAppNotificationService service, INotificationContext notifications, CancellationToken ct) => (await service.ReadAll(ct)).ToHttpResult(notifications));
    }
}
