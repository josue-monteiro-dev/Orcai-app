using Orcai.Application;
namespace Orcai.Api.Utils;

public static class ServiceResultExtensions
{
    public static IResult ToHttpResult(this ServiceResult result, INotificationContext notifications)
    {
        if (notifications.HasNotifications)
        {
            var errors = notifications.Items.GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.Select(n => n.Message).Distinct().ToArray());
            var status = notifications.Items.Any(x => x.Kind == NotificationKind.Conflict) ? 409 : 400;
            return Results.ValidationProblem(errors, statusCode: status, detail: string.Join(" ", notifications.Items.Select(x => x.Message)));
        }
        return result.Outcome switch
        {
            ServiceOutcome.Ok when result.Value is DocumentResponse document => Results.File(document.Content, document.ContentType, document.FileName),
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.Created => Results.Created(result.Location!, result.Value),
            ServiceOutcome.NoContent => Results.NoContent(),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Forbidden => Results.Forbid(),
            ServiceOutcome.Unauthorized => Results.Unauthorized(),
            _ => throw new InvalidOperationException("Invalid service outcome without notifications.")
        };
    }
}
