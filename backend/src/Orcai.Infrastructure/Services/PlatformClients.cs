using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>
/// The platform admin's business is the platform's client portfolio (as in ClinicOS): every other business becomes a
/// customer there, with an opportunity that is won when the business pays. Writes run in their own scope, scoped to
/// the admin's business, so they pass the tenant write guard and never touch the caller's change tracker.
/// </summary>
public sealed class PlatformClients(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<PlatformClients> logger)
{
    public string AdminEmail => configuration["Platform:AdminEmail"] is { Length: > 0 } email ? email : PlatformAdmin.DefaultEmail;

    /// <summary>Adds the business to the admin's CRM. Never fails the caller: a sign-up must not depend on it.</summary>
    public Task Ensure(Guid businessId, CancellationToken ct) => Run(businessId, null, null, ct);

    /// <summary>A confirmed plan payment wins the business's opportunity.</summary>
    public Task Paid(Guid businessId, CancellationToken ct) => Run(businessId, LeadStage.Won, null, ct);

    /// <summary>Automatic stage from how the business uses the platform (see <see cref="Lifecycle.PlatformStages"/>).</summary>
    public Task SetStage(Guid businessId, LeadStage stage, string? lostReason, CancellationToken ct) => Run(businessId, stage, lostReason, ct);

    /// <summary>
    /// Automatic moves never undo a decision taken later in the funnel by hand: Qualified only advances a new or contacted
    /// opportunity, Won and Lost follow payment, and the same stage is not written again.
    /// </summary>
    private static bool ShouldMove(LeadStage current, LeadStage next) => next switch
    {
        LeadStage.Qualified => current is LeadStage.New or LeadStage.Contacted,
        _ => current != next
    };

    /// <summary>Adds every business that is not in the admin's CRM yet: accounts created before the rule, or while it failed.</summary>
    public async Task SyncAll(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
            var admin = await AdminBusiness(db, ct);
            if (admin == null) return;
            var linked = db.Customers.IgnoreQueryFilters().Where(x => x.BusinessId == admin && x.PlatformBusinessId != null).Select(x => x.PlatformBusinessId);
            var missing = await db.Businesses.IgnoreQueryFilters().Where(x => x.Id != admin && !linked.Contains(x.Id))
                .OrderBy(x => x.CreatedAt).Select(x => x.Id).ToListAsync(ct);
            foreach (var id in missing) await Run(id, null, null, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Platform client sync failed.");
        }
    }

    private async Task Run(Guid businessId, LeadStage? stage, string? lostReason, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
            var admin = await AdminBusiness(db, ct);
            if (admin == null || admin == businessId) return;
            var client = await db.Businesses.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == businessId)
                .Select(x => new { x.Name, x.Phone, x.WhatsApp, x.CreatedAt,
                    ReferrerName = db.Businesses.IgnoreQueryFilters().Where(r => r.Id == x.ReferredByBusinessId).Select(r => r.Name).FirstOrDefault(),
                    OwnerName = db.Users.Where(u => u.Id == x.OwnerId).Select(u => u.Name).FirstOrDefault(),
                    OwnerEmail = db.Users.Where(u => u.Id == x.OwnerId).Select(u => u.Email).FirstOrDefault() })
                .SingleOrDefaultAsync(ct);
            if (client == null) return;

            scope.ServiceProvider.GetRequiredService<ICurrentTenant>().BusinessId = admin;
            var customer = await db.Customers.SingleOrDefaultAsync(x => x.PlatformBusinessId == businessId, ct);
            if (customer == null)
            {
                customer = new Customer
                {
                    BusinessId = admin.Value,
                    PlatformBusinessId = businessId,
                    Name = client.Name,
                    Email = client.OwnerEmail,
                    Phone = client.Phone,
                    WhatsApp = client.WhatsApp,
                    Notes = $"Empresa cadastrada no Orçaí em {client.CreatedAt.ToLocalBrazil():dd/MM/yyyy}" + (client.OwnerName is { Length: > 0 } owner ? $" por {owner}." : ".")
                };
                db.Customers.Add(customer);
            }
            var lead = await db.Leads.Where(x => x.CustomerId == customer.Id && x.Title == PlatformAdmin.LeadTitle)
                .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (lead == null)
            {
                lead = new Lead
                {
                    BusinessId = admin.Value,
                    CustomerId = customer.Id,
                    Title = PlatformAdmin.LeadTitle,
                    Source = client.ReferrerName is { Length: > 0 } referrer ? $"Indicação de {referrer}" : PlatformAdmin.LeadSource
                };
                db.Leads.Add(lead);
            }
            if (stage is { } next && ShouldMove(lead.Stage, next))
            {
                lead.Stage = next;
                lead.LostReason = next == LeadStage.Lost ? lostReason : null;
                lead.UpdatedAt = DateTime.UtcNow;
            }
            if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Two deliveries at once may race on the unique link; the other one already added it.
            logger.LogWarning(exception, "Business {BusinessId} could not be added to the platform CRM.", businessId);
        }
    }

    private async Task<Guid?> AdminBusiness(OrcaiDbContext db, CancellationToken ct)
    {
        var email = AdminEmail.Trim().ToLowerInvariant();
        return await db.Businesses.IgnoreQueryFilters().Where(b => db.Users.Any(u => u.Id == b.OwnerId && u.Email == email))
            .OrderBy(b => b.CreatedAt).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
    }
}
