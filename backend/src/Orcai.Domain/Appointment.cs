namespace Orcai.Domain;

public enum AppointmentType { Visit, Service, Meeting, Call, Other }
public enum AppointmentStatus { Scheduled, Completed, Cancelled, NoShow }

public sealed class Appointment : TenantEntity
{
    public Guid Version { get; set; } = Guid.NewGuid();
    public Guid? CustomerId { get; set; }
    public string Title { get; set; } = "";
    public AppointmentType Type { get; set; } = AppointmentType.Visit;
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Scheduled;
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public string? Location { get; set; }
    public string? Notes { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
