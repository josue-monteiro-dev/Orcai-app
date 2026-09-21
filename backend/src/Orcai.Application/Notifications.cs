namespace Orcai.Application;

public enum NotificationKind { Validation, Conflict }
public sealed record Notification(string Key, string Message, NotificationKind Kind = NotificationKind.Validation);
public interface INotificationContext
{
    IReadOnlyList<Notification> Items { get; }
    bool HasNotifications { get; }
    void Add(string key, string message, NotificationKind kind = NotificationKind.Validation);
}
public sealed class NotificationContext : INotificationContext
{
    private readonly List<Notification> items = [];
    public IReadOnlyList<Notification> Items => items.AsReadOnly();
    public bool HasNotifications => items.Count != 0;
    public void Add(string key, string message, NotificationKind kind = NotificationKind.Validation)
    {
        var notification = new Notification(key, message, kind);
        if (!items.Contains(notification)) items.Add(notification);
    }
}
public enum ServiceOutcome { Ok, Created, NoContent, NotFound, Forbidden, Unauthorized, Invalid }
public sealed record ServiceResult(ServiceOutcome Outcome, object? Value = null, string? Location = null);
public sealed record DocumentResponse(byte[] Content, string ContentType, string FileName);
