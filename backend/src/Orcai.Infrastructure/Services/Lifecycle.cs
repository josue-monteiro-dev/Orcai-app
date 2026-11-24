using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>
/// Periodic platform work, across every business: trial reminders by e-mail, the stage of each business in the platform
/// owner's CRM, and referral rewards. Each step is idempotent, so a missed or repeated run does no harm.
/// </summary>
public sealed class Lifecycle(IServiceScopeFactory scopes, IEmailSender email, IConfiguration configuration, PlatformClients platformClients, ILogger<Lifecycle> logger)
{
    private string AppUrl => (configuration["Frontend:Origin"] ?? "http://localhost:5173").TrimEnd('/');

    public async Task Run(CancellationToken ct)
    {
        await Step("admin sign-up notices", () => AdminSignupNotices(DateTime.UtcNow, ct));
        await Step("trial e-mails", () => TrialEmails(DateTime.UtcNow, ct));
        await Step("platform CRM stages", () => PlatformStages(DateTime.UtcNow, ct));
        await Step("referral rewards", () => ReferralRewards(DateTime.UtcNow, ct));
    }

    private async Task Step(string name, Func<Task> action)
    {
        try { await action(); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Lifecycle step {Step} failed.", name);
        }
    }

    /// <summary>
    /// Tells the platform admin about each business created in the last 2 days, once. The window keeps a first run from
    /// mailing about every account that already existed.
    /// </summary>
    public async Task AdminSignupNotices(DateTime now, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        var adminEmail = platformClients.AdminEmail.Trim();
        var adminLower = adminEmail.ToLowerInvariant();
        var since = now.AddDays(-2);
        var signups = await (
            from b in db.Businesses.IgnoreQueryFilters().AsNoTracking()
            join u in db.Users.AsNoTracking() on b.OwnerId equals u.Id
            where b.CreatedAt > since && b.CreatedAt <= now && u.Email != adminLower
                && !db.BusinessEmails.Any(e => e.BusinessId == b.Id && e.Kind == LifecycleEmails.AdminSignup)
            orderby b.CreatedAt
            select new { b.Id, b.Name, b.Phone, b.Segment, b.CreatedAt, Referred = b.ReferredByBusinessId != null, u.Email, OwnerName = u.Name })
            .ToListAsync(ct);

        foreach (var s in signups)
            await Send(db, s.Id, LifecycleEmails.AdminSignup, adminEmail, $"Novo cliente no Orçaí: {s.Name}",
                $"Um novo cliente se cadastrou no Orçaí.\n\nEmpresa: {s.Name}\nResponsável: {s.OwnerName}\nE-mail: {s.Email}\nTelefone: {s.Phone ?? "-"}\nRamo: {s.Segment ?? "-"}\nIndicação: {(s.Referred ? "sim" : "não")}\nCadastro: {s.CreatedAt.ToLocalBrazil():dd/MM/yyyy HH:mm}\n\nPainel admin:\n{AppUrl}/app/admin\n", ct);
    }

    /// <summary>Day 1 nudge to the first quote, a warning 2 days before the trial ends, and a note when it ends.</summary>
    public async Task TrialEmails(DateTime now, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        var adminEmail = platformClients.AdminEmail.Trim().ToLowerInvariant();
        // Only accounts that never paid and are still close to the trial: older ones are left alone.
        var candidates = await (
            from b in db.Businesses.IgnoreQueryFilters().AsNoTracking()
            join u in db.Users.AsNoTracking() on b.OwnerId equals u.Id
            where b.TrialEndsAt != null && b.PaidThrough == null && u.BlockedAt == null && u.Email != adminEmail
                && b.TrialEndsAt > now.AddDays(-3)
            select new { b.Id, b.Name, b.CreatedAt, TrialEndsAt = b.TrialEndsAt!.Value, u.Email, OwnerName = u.Name,
                Sent = db.BusinessEmails.Where(e => e.BusinessId == b.Id).Select(e => e.Kind).ToList(),
                Quotes = db.Quotes.IgnoreQueryFilters().Count(q => q.BusinessId == b.Id) })
            .ToListAsync(ct);

        foreach (var b in candidates)
        {
            var first = FirstName(b.OwnerName);
            if (b.TrialEndsAt <= now)
            {
                if (!b.Sent.Contains(LifecycleEmails.TrialEnded))
                    await Send(db, b.Id, LifecycleEmails.TrialEnded, b.Email, "Seu teste do Orçaí terminou | seus dados continuam salvos",
                        $"Olá, {first}!\n\nO teste grátis do Orçaí para {b.Name} terminou. Seus clientes, produtos e orçamentos continuam salvos, e os links já enviados continuam abrindo.\n\nPara voltar a criar e enviar orçamentos, escolha um plano:\n{AppUrl}/app/plan\n\nQualquer dúvida, é só responder este e-mail.\n\nEquipe Orçaí", ct);
            }
            else if (b.TrialEndsAt - now <= TimeSpan.FromDays(2))
            {
                if (!b.Sent.Contains(LifecycleEmails.TrialEnding))
                    await Send(db, b.Id, LifecycleEmails.TrialEnding, b.Email, "Seu teste do Orçaí acaba em 2 dias",
                        $"Olá, {first}!\n\nO teste grátis do Orçaí para {b.Name} vai até {b.TrialEndsAt.ToLocalBrazil():dd/MM}.\n\nPara continuar enviando orçamentos sem interrupção, assine no cartão ou pague no Pix. No plano anual você economiza 10%:\n{AppUrl}/app/plan\n\nEquipe Orçaí", ct);
            }
            else if (now - b.CreatedAt >= TimeSpan.FromHours(20) && b.Quotes == 0 && !b.Sent.Contains(LifecycleEmails.Welcome))
            {
                await Send(db, b.Id, LifecycleEmails.Welcome, b.Email, "Crie seu primeiro orçamento no Orçaí em 2 minutos",
                    $"Olá, {first}!\n\nVocê criou a conta de {b.Name} no Orçaí, mas ainda não montou nenhum orçamento.\n\nÉ rápido: escolha o cliente, adicione os itens e mande o link pelo WhatsApp. O cliente vê, aprova e você é avisado na hora.\n\nCriar o primeiro orçamento:\n{AppUrl}/app/quotes/new\n\nSeu teste vai até {b.TrialEndsAt.ToLocalBrazil():dd/MM}.\n\nEquipe Orçaí", ct);
            }
        }
    }

    /// <summary>
    /// Moves each business in the platform owner's CRM: Qualified once it sends a quote, Won while it pays, Lost when the
    /// trial ended more than 7 days ago without paying. A won business that stops paying goes back to Lost.
    /// </summary>
    public async Task PlatformStages(DateTime now, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        var rows = await db.Businesses.IgnoreQueryFilters().AsNoTracking()
            .Select(b => new
            {
                b.Id, b.TrialEndsAt, b.PaidThrough,
                Sent = db.Quotes.IgnoreQueryFilters().Any(q => q.BusinessId == b.Id && q.Status != QuoteStatus.Draft)
            }).ToListAsync(ct);
        foreach (var b in rows)
        {
            if (b.PaidThrough > now) await platformClients.SetStage(b.Id, LeadStage.Won, null, ct);
            else if (b.TrialEndsAt is { } end && end < now.AddDays(-7))
                await platformClients.SetStage(b.Id, LeadStage.Lost, b.PaidThrough == null ? "Teste encerrado sem assinatura" : "Assinatura não renovada", ct);
            else if (b.Sent) await platformClients.SetStage(b.Id, LeadStage.Qualified, null, ct);
        }
    }

    /// <summary>
    /// The referrer earns a free month once the referred business has paid and kept the plan past the withdrawal period,
    /// so a purchase undone within 7 days earns nothing.
    /// </summary>
    public async Task ReferralRewards(DateTime now, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        var settled = now.AddDays(-(BillingRules.WithdrawalDays + 1));
        var due = await db.Businesses.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.ReferredByBusinessId != null && b.ReferralRewardedAt == null
                && db.BillingPayments.IgnoreQueryFilters().Any(p => p.BusinessId == b.Id && p.PaidAt != null && p.PaidAt <= settled
                    && (p.Status == "CONFIRMED" || p.Status == "RECEIVED" || p.Status == "RECEIVED_IN_CASH")))
            .Select(b => new { b.Id, b.Name, Referrer = b.ReferredByBusinessId!.Value }).ToListAsync(ct);
        foreach (var item in due) await Reward(item.Id, item.Name, item.Referrer, now, ct);
    }

    private async Task Reward(Guid referredId, string referredName, Guid referrerId, DateTime now, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ICurrentTenant>();

        // Marked on the referred business first: if the referrer's update fails, the month is not granted twice.
        tenant.BusinessId = referredId;
        var referred = await db.Businesses.SingleAsync(ct);
        if (referred.ReferralRewardedAt != null) return;
        referred.ReferralRewardedAt = now;
        await db.SaveChangesAsync(ct);

        db.ClearTracking();
        tenant.BusinessId = referrerId;
        var referrer = await db.Businesses.SingleOrDefaultAsync(ct);
        if (referrer == null) return;
        referrer.BonusUntil = Referrals.ExtendBonus(referrer, now);
        db.AppNotifications.Add(new AppNotification
        {
            BusinessId = referrerId,
            Type = AppNotificationType.ReferralReward,
            Title = "Você ganhou 1 mês grátis",
            Message = $"{referredName} assinou o Orçaí pela sua indicação. Seu acesso foi estendido até {referrer.BonusUntil.Value.ToLocalBrazil():dd/MM/yyyy}.",
            Link = "/app/plan",
            DedupKey = "referral:" + referredId
        });
        await db.SaveChangesAsync(ct);
        var owner = await db.Users.AsNoTracking().Where(u => u.Id == referrer.OwnerId).Select(u => new { u.Email, u.Name }).SingleAsync(ct);
        await Send(db, referrerId, LifecycleEmails.ReferralReward + ":" + referredId, owner.Email, "Você ganhou 1 mês grátis no Orçaí",
            $"Olá, {FirstName(owner.Name)}!\n\n{referredName} assinou o Orçaí pela sua indicação. Como agradecimento, seu acesso foi estendido em 1 mês, até {referrer.BonusUntil.Value.ToLocalBrazil():dd/MM/yyyy}.\n\nContinue indicando: cada empresa que assinar vale mais um mês.\n{AppUrl}/app/plan\n\nEquipe Orçaí", ct);
        await scope.ServiceProvider.GetRequiredService<CacheInvalidation>().Entry(CacheEntries.UserAccess(referrer.OwnerId));
    }

    /// <summary>Sends once per business and kind. Without SMTP the e-mail is not recorded, so it goes out once it is configured.</summary>
    internal async Task Send(OrcaiDbContext db, Guid businessId, string kind, string recipient, string subject, string body, CancellationToken ct)
    {
        if (await db.BusinessEmails.AnyAsync(x => x.BusinessId == businessId && x.Kind == kind, ct)) return;
        try { await email.Send(recipient, subject, body, ct); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Lifecycle e-mail {Kind} to business {BusinessId} was not sent.", kind, businessId);
            return;
        }
        db.BusinessEmails.Add(new BusinessEmail { BusinessId = businessId, Kind = kind });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ClearTracking(); } // Another instance recorded it at the same time.
    }

    private static string FirstName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}
