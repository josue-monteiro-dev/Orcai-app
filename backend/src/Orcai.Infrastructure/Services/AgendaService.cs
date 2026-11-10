using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class AgendaService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications, IValidator<AppointmentRequest> validator) : ServiceBase(notifications), IAgendaService
{
    public Task<ServiceResult> List(DateTimeOffset? from, DateTimeOffset? to, Guid? customerId, CancellationToken ct) => Execute(async () =>
        {
            var query = db.Appointments.AsNoTracking();
            if (from != null) { var start = from.Value.UtcDateTime; query = query.Where(x => x.EndsAt > start); }
            if (to != null) { var end = to.Value.UtcDateTime; query = query.Where(x => x.StartsAt < end); }
            if (customerId != null) query = query.Where(x => x.CustomerId == customerId);
            var rows = await query.OrderBy(x => x.StartsAt).Take(500).ToListAsync(ct);
            var ids = rows.Where(x => x.CustomerId != null).Select(x => x.CustomerId!.Value).Distinct().ToArray();
            var customers = await db.Customers.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            return Ok(rows.Select(x => ToResponse(x, x.CustomerId is Guid id ? customers.GetValueOrDefault(id) : null)));
        });

    public Task<ServiceResult> Create(AppointmentRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(validator, r, ct)) return Invalid();
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            var appointment = new Appointment { BusinessId = businessId };
            var error = await Check(r, appointment.Id, true, ct); if (error != null) return error;
            Apply(r, appointment);
            db.Appointments.Add(appointment);
            await db.SaveChangesAsync(ct);
            return Created("/api/agenda/" + appointment.Id, await Detail(appointment, ct));
        });

    public Task<ServiceResult> Update(Guid id, AppointmentRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(validator, r, ct)) return Invalid();
            var appointment = await db.Appointments.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (appointment == null) return NotFound();
            var error = await Check(r, id, appointment.Status == AppointmentStatus.Scheduled, ct); if (error != null) return error;
            Apply(r, appointment);
            await db.SaveChangesAsync(ct);
            return Ok(await Detail(appointment, ct));
        });

    public Task<ServiceResult> SetStatus(Guid id, AppointmentStatusRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!Enum.IsDefined(r.Status)) return Reject("Situação inválida.", key: nameof(r.Status));
            var appointment = await db.Appointments.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (appointment == null) return NotFound();
            if (r.Status == AppointmentStatus.Scheduled && appointment.Status != AppointmentStatus.Scheduled
                && await Overlaps(appointment.StartsAt, appointment.EndsAt, id, ct))
                return Reject("Já existe um compromisso nesse horário.", NotificationKind.Conflict);
            appointment.Status = r.Status;
            appointment.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Ok(await Detail(appointment, ct));
        });

    public Task<ServiceResult> Delete(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var appointment = await db.Appointments.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (appointment == null) return NotFound();
            db.Appointments.Remove(appointment);
            await db.SaveChangesAsync(ct);
            return NoContent();
        });

    private async Task<ServiceResult?> Check(AppointmentRequest r, Guid id, bool checkOverlap, CancellationToken ct)
    {
        if (r.CustomerId != null && !await db.Customers.AnyAsync(x => x.Id == r.CustomerId, ct))
            return Reject("Selecione um cliente da sua empresa.", key: nameof(r.CustomerId));
        if (checkOverlap && await Overlaps(r.StartsAt.UtcDateTime, r.EndsAt.UtcDateTime, id, ct))
            return Reject("Já existe um compromisso nesse horário.", NotificationKind.Conflict);
        return null;
    }

    private Task<bool> Overlaps(DateTime start, DateTime end, Guid id, CancellationToken ct) =>
        db.Appointments.AnyAsync(x => x.Id != id && x.Status == AppointmentStatus.Scheduled && x.StartsAt < end && x.EndsAt > start, ct);

    private static void Apply(AppointmentRequest r, Appointment appointment)
    {
        appointment.CustomerId = r.CustomerId;
        appointment.Title = r.Title.Trim();
        appointment.Type = r.Type;
        appointment.StartsAt = r.StartsAt.UtcDateTime;
        appointment.EndsAt = r.EndsAt.UtcDateTime;
        appointment.Location = string.IsNullOrWhiteSpace(r.Location) ? null : r.Location.Trim();
        appointment.Notes = r.Notes;
        appointment.UpdatedAt = DateTime.UtcNow;
    }

    private async Task<object> Detail(Appointment appointment, CancellationToken ct)
    {
        var customer = appointment.CustomerId == null ? null : await db.Customers.AsNoTracking().Where(x => x.Id == appointment.CustomerId).Select(x => x.Name).SingleOrDefaultAsync(ct);
        return ToResponse(appointment, customer);
    }

    private static object ToResponse(Appointment x, string? customerName) =>
        new { x.Id, x.CustomerId, CustomerName = customerName, x.Title, x.Type, x.Status, x.StartsAt, x.EndsAt, x.Location, x.Notes };
}
