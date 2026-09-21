using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public abstract class ServiceBase(INotificationContext notifications)
{
    protected ServiceResult Ok(object? value) => new(ServiceOutcome.Ok, value);
    protected ServiceResult Created(string location, object value) => new(ServiceOutcome.Created, value, location);
    protected ServiceResult NoContent() => new(ServiceOutcome.NoContent);
    protected ServiceResult NotFound() => new(ServiceOutcome.NotFound);
    protected ServiceResult Forbid() => new(ServiceOutcome.Forbidden);
    protected ServiceResult Unauthorized() => new(ServiceOutcome.Unauthorized);
    protected ServiceResult Invalid() => new(ServiceOutcome.Invalid);
    protected ServiceResult Reject(string message, NotificationKind kind = NotificationKind.Validation, string key = "")
    {
        notifications.Add(key, message, kind);
        return Invalid();
    }
    protected async Task<bool> Validate<T>(IValidator<T> validator, T request, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(request, ct);
        foreach (var error in result.Errors) notifications.Add(error.PropertyName, error.ErrorMessage);
        return result.IsValid;
    }
    protected async Task<ServiceResult> Execute(Func<Task<ServiceResult>> action)
    {
        if (notifications.HasNotifications) return Invalid();
        try { return await action(); }
        catch (BusinessRuleException ex) { return Reject(ex.Message, NotificationKind.Conflict); }
        catch (DbUpdateConcurrencyException) { return Reject("Este registro mudou em outra sessão. Atualize a página e tente novamente.", NotificationKind.Conflict); }
    }
}
