using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>
/// Plan purchase through the Asaas hosted checkout. Nothing in a webhook is trusted: every payment is read back from
/// the Asaas API and checked against the checkout (value, method, payer, recurrence) before granting access.
/// </summary>
public sealed class BillingService(IApplicationDbContext db, ICurrentTenant tenant, IAsaasClient asaas, CacheInvalidation invalidation,
    INotificationContext notifications, ILogger<BillingService> logger, PlatformClients platformClients, IEmailSender email, QuoteCheckoutPayments quotePayments) : ServiceBase(notifications), IBillingService
{
    private static readonly TimeSpan CheckoutLifetime = TimeSpan.FromMinutes(60);

    public Task<ServiceResult> Overview(CancellationToken ct) => Execute(async () =>
        {
            var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
            var now = DateTime.UtcNow;
            var plans = (await db.Plans.AsNoTracking().Where(x => x.IsActive || x.Code == business.PlanCode).OrderBy(x => x.SortOrder).ToListAsync(ct))
                .Select(x => new { x.Code, x.Name, x.MonthlyPrice, x.IncludesAgent, x.AnnualPrice, x.AnnualDiscountPercent, x.SemiannualPrice, x.SemiannualDiscountPercent, x.MonthlyQuotes }).ToList();
            var recurring = await ActiveRecurrence(ct);
            var pending = await db.BillingCheckouts.AsNoTracking().Where(x => x.Status == BillingCheckoutStatus.Pending && x.CreatedAt > now - CheckoutLifetime)
                .OrderByDescending(x => x.CreatedAt).Select(x => new { x.PlanCode, x.Method, x.Months, x.CheckoutUrl }).FirstOrDefaultAsync(ct);
            // Platform admins never pay (the access check already exempts them): no trial, expiry or plan offer.
            var exempt = await OwnerIsAdmin(business.OwnerId, ct);
            var until = exempt ? null : BillingRules.AccessUntil(business.TrialEndsAt, business.PaidThrough, business.BonusUntil);
            var withdrawable = await Withdrawable(now, ct);
            return Ok(new
            {
                CheckoutAvailable = asaas.IsConfigured && !exempt,
                Exempt = exempt,
                business.PlanCode,
                business.TrialEndsAt,
                business.PaidThrough,
                business.BonusUntil,
                AccessUntil = until,
                Unlimited = until == null,
                Expired = until <= now,
                OnTrial = !exempt && business.TrialEndsAt > now && !(business.PaidThrough > now),
                RecurringPlanCode = recurring?.PlanCode,
                RecurringMonths = recurring?.Months,
                CanRenewPix = recurring == null && !(business.PaidThrough > now.AddDays(BillingRules.PixRenewalWindowDays)),
                Pending = pending,
                Withdrawal = withdrawable is { } w
                    ? new { Until = BillingRules.WithdrawalDeadline(w.Checkout.PaidAt!.Value), Amount = w.Charges.Sum(x => x.Amount), w.Checkout.PlanCode, w.Checkout.Months }
                    : null,
                Plans = plans
            });
        });

    public Task<ServiceResult> Start(StartCheckoutRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            if (!asaas.IsConfigured) return Reject("O pagamento online ainda não está disponível. Fale com a gente pelo WhatsApp.", NotificationKind.Conflict);
            BillingMethod method;
            if (r.Method == "card") method = BillingMethod.Card;
            else if (r.Method == "pix") method = BillingMethod.Pix;
            else return Reject("Escolha cartão ou Pix.", key: nameof(r.Method));
            if (BillingRules.MonthsFor(r.Period) is not int months) return Reject("Escolha mensal, semestral ou anual.", key: nameof(r.Period));
            var plan = await db.Plans.AsNoTracking().SingleOrDefaultAsync(x => x.Code == r.PlanCode && x.IsActive, ct);
            if (plan == null) return Reject("Plano inválido.", key: nameof(r.PlanCode));
            var amount = plan.PriceFor(months);
            if (amount == null) return Reject(months == BillingRules.AnnualMonths ? "Este plano não tem opção anual." : "Este plano não tem opção semestral.", key: nameof(r.Period));
            if (amount < BillingRules.MinimumAmount) return Reject("Este plano não pode ser pago online.", NotificationKind.Conflict);

            var now = DateTime.UtcNow;
            var reusable = await db.BillingCheckouts.AsNoTracking().Where(x => x.Status == BillingCheckoutStatus.Pending && x.PlanCode == plan.Code
                && x.Method == method && x.Months == months && x.CreatedAt > now - CheckoutLifetime + TimeSpan.FromMinutes(5) && x.CheckoutUrl != null)
                .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (reusable != null) return Ok(new { Url = reusable.CheckoutUrl });

            if (await ActiveRecurrence(ct) != null)
                return Reject("Você já tem uma assinatura no cartão. Para trocar de plano ou forma de pagamento, cancele a atual primeiro.", NotificationKind.Conflict);
            var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
            if (await OwnerIsAdmin(business.OwnerId, ct))
                return Reject("A conta de administrador não paga assinatura.", NotificationKind.Conflict);
            if (method == BillingMethod.Pix && business.PaidThrough > now.AddDays(BillingRules.PixRenewalWindowDays))
                return Reject($"O próximo período pode ser pago a partir de {business.PaidThrough.Value.AddDays(-BillingRules.PixRenewalWindowDays).ToLocalBrazil():dd/MM}.", NotificationKind.Conflict);

            var checkout = new BillingCheckout
            {
                BusinessId = businessId,
                PlanCode = plan.Code,
                Method = method,
                Months = months,
                Amount = amount.Value,
                CycleStartsAt = business.PaidThrough > now ? business.PaidThrough.Value : now
            };
            db.BillingCheckouts.Add(checkout);
            await db.SaveChangesAsync(ct);
            try
            {
                var session = await asaas.CreateCheckout(checkout, plan.Name, ct);
                checkout.ProviderCheckoutId = session.Id;
                checkout.CheckoutUrl = session.Url;
                checkout.Status = BillingCheckoutStatus.Pending;
            }
            catch (AsaasException exception)
            {
                logger.LogWarning(exception, "Asaas checkout {CheckoutId} could not be created.", checkout.Id);
                checkout.Status = BillingCheckoutStatus.Failed;
            }
            checkout.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return checkout.Status == BillingCheckoutStatus.Pending
                ? Ok(new { Url = checkout.CheckoutUrl })
                : Reject("Não foi possível abrir o pagamento agora. Tente de novo em alguns minutos.", NotificationKind.Conflict);
        });

    public Task<ServiceResult> Sync(CancellationToken ct) => Execute(async () =>
        {
            if (!asaas.IsConfigured) return NoContent();
            var since = DateTime.UtcNow.AddDays(-2);
            var checkouts = await db.BillingCheckouts.Where(x => x.ProviderCheckoutId != null && x.CreatedAt > since
                && (x.Status == BillingCheckoutStatus.Pending || x.Status == BillingCheckoutStatus.Paid)).OrderByDescending(x => x.CreatedAt).Take(3).ToListAsync(ct);
            try
            {
                foreach (var checkout in checkouts)
                    foreach (var payment in await asaas.CheckoutPayments(checkout.ProviderCheckoutId!, ct))
                        await Apply(checkout, payment, ct);
            }
            catch (AsaasException exception)
            {
                logger.LogWarning(exception, "Asaas reconciliation failed for business {BusinessId}.", tenant.BusinessId);
                return Reject("Não foi possível confirmar o pagamento agora. Ele será confirmado automaticamente assim que o Asaas avisar.", NotificationKind.Conflict);
            }
            return NoContent();
        });

    public Task<ServiceResult> CancelSubscription(CancellationToken ct) => Execute(async () =>
        {
            var recurring = await ActiveRecurrence(ct);
            if (recurring?.ProviderSubscriptionId == null) return Reject("Não há assinatura no cartão para cancelar.", NotificationKind.Conflict);
            try
            {
                await asaas.CancelSubscription(recurring.ProviderSubscriptionId, ct);
            }
            catch (AsaasException exception)
            {
                logger.LogWarning(exception, "Asaas subscription {SubscriptionId} could not be cancelled.", recurring.ProviderSubscriptionId);
                return Reject("Não foi possível cancelar agora. Tente de novo em alguns minutos.", NotificationKind.Conflict);
            }
            recurring.Status = BillingCheckoutStatus.Cancelled;
            recurring.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            // The months already paid remain: access lasts until the end of the paid period.
            return NoContent();
        });

    public Task<ServiceResult> Withdraw(CancellationToken ct) => Execute(async () =>
        {
            if (!asaas.IsConfigured) return Reject("O pagamento online não está disponível agora. Fale com a gente pelo WhatsApp.", NotificationKind.Conflict);
            if (await Withdrawable(DateTime.UtcNow, ct) is not { } found)
                return Reject($"O prazo de {BillingRules.WithdrawalDays} dias para desistir da compra já passou, ou não há compra paga para desistir.", NotificationKind.Conflict);
            var (checkout, charges) = found;
            try
            {
                // Renewal stops first: a refund without it would be followed by a new charge.
                if (checkout.Method == BillingMethod.Card && checkout.ProviderSubscriptionId != null && checkout.Status != BillingCheckoutStatus.Cancelled)
                    await asaas.CancelSubscription(checkout.ProviderSubscriptionId, ct);
                checkout.Status = BillingCheckoutStatus.Cancelled;
                checkout.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                foreach (var charge in charges)
                {
                    var refunded = await asaas.RefundPayment(charge.ProviderPaymentId, ct);
                    // A card refund may still show as confirmed while Asaas processes it; access ends now anyway.
                    charge.Status = refunded.Status is "CONFIRMED" or "RECEIVED" or "RECEIVED_IN_CASH" ? "REFUND_REQUESTED" : refunded.Status;
                    await db.SaveChangesAsync(ct);
                }
            }
            catch (AsaasException exception)
            {
                logger.LogWarning(exception, "Withdrawal of checkout {CheckoutId} could not be completed.", checkout.Id);
                await RecomputePaidThrough(ct);
                return Reject("Não foi possível concluir o reembolso agora. Tente de novo em alguns minutos ou fale com a gente pelo WhatsApp.", NotificationKind.Conflict);
            }
            await RecomputePaidThrough(ct);
            return NoContent();
        });

    /// <summary>The latest purchase still inside the withdrawal period, with the charges it confirmed.</summary>
    private async Task<(BillingCheckout Checkout, List<BillingPayment> Charges)?> Withdrawable(DateTime now, CancellationToken ct)
    {
        var since = now.AddDays(-(BillingRules.WithdrawalDays + 1));
        var checkout = await db.BillingCheckouts.Where(x => x.PaidAt != null && x.PaidAt > since).OrderByDescending(x => x.PaidAt).FirstOrDefaultAsync(ct);
        if (checkout == null || BillingRules.WithdrawalDeadline(checkout.PaidAt!.Value) <= now) return null;
        var charges = await db.BillingPayments.Where(x => x.CheckoutId == checkout.Id
            && (x.Status == "CONFIRMED" || x.Status == "RECEIVED" || x.Status == "RECEIVED_IN_CASH")).ToListAsync(ct);
        return charges.Count == 0 ? null : (checkout, charges);
    }

    /// <summary>Refunds and chargebacks take the period back: the paid period always comes from the confirmed charges.</summary>
    private async Task RecomputePaidThrough(CancellationToken ct)
    {
        var business = await db.Businesses.SingleAsync(ct);
        var paidThrough = await db.BillingPayments.Where(x => x.Status == "CONFIRMED" || x.Status == "RECEIVED" || x.Status == "RECEIVED_IN_CASH")
            .MaxAsync(x => (DateTime?)x.CoverageEndsAt, ct);
        if (business.PaidThrough == paidThrough) return;
        business.PaidThrough = paidThrough;
        await db.SaveChangesAsync(ct);
        await invalidation.Entry(CacheEntries.UserAccess(business.OwnerId));
    }

    public async Task ProcessWebhook(JsonElement payload, CancellationToken ct)
    {
        var eventId = Text(payload, "id");
        var eventType = Text(payload, "event");
        if (eventId is not { Length: > 0 and <= 100 } || eventType is not { Length: > 0 and <= 100 }) return;
        if (await db.ProcessedBillingWebhooks.AnyAsync(x => x.Id == eventId, ct)) return;

        if (payload.TryGetProperty("payment", out var paymentPayload) && Text(paymentPayload, "id") is { } paymentId)
        {
            var payment = await asaas.Payment(paymentId, ct);
            var checkout = await FindCheckout(payment, ct);
            if (checkout == null)
            {
                // A customer paying a quote through the link; anything else belongs to another product on the same account.
                if (QuotePayments.ChargeId(payment.ExternalReference) is not { } chargeId || !await quotePayments.Apply(chargeId, payment, ct)) return;
                db.ProcessedBillingWebhooks.Add(new ProcessedBillingWebhook { Id = eventId, EventType = eventType });
                await SaveProcessed(eventId, ct);
                return;
            }
            await Apply(checkout, payment, ct);
            if (payment.Status == "OVERDUE" && !payment.Deleted) await NotifyOverdue(checkout, payment, ct);
        }
        else if (payload.TryGetProperty("checkout", out var session) && Text(session, "id") is { } sessionId)
        {
            var checkout = await Scoped(db.BillingCheckouts.IgnoreQueryFilters().Where(x => x.ProviderCheckoutId == sessionId), ct);
            if (checkout == null) return;
            foreach (var payment in await asaas.CheckoutPayments(sessionId, ct)) await Apply(checkout, payment, ct);
            if (checkout.Status == BillingCheckoutStatus.Pending && eventType is "CHECKOUT_CANCELED" or "CHECKOUT_EXPIRED")
            {
                checkout.Status = eventType == "CHECKOUT_CANCELED" ? BillingCheckoutStatus.Cancelled : BillingCheckoutStatus.Expired;
                checkout.UpdatedAt = DateTime.UtcNow;
            }
        }
        else if (payload.TryGetProperty("subscription", out var contract) && Text(contract, "id") is { } subscriptionId)
        {
            var checkout = await Scoped(db.BillingCheckouts.IgnoreQueryFilters().Where(x => x.ProviderSubscriptionId == subscriptionId).OrderBy(x => x.CreatedAt), ct);
            if (checkout == null) return;
            var details = await asaas.Subscription(subscriptionId, ct);
            if (details.Deleted || details.Status != "ACTIVE")
            {
                checkout.Status = BillingCheckoutStatus.Cancelled;
                checkout.UpdatedAt = DateTime.UtcNow;
            }
        }
        else return;

        db.ProcessedBillingWebhooks.Add(new ProcessedBillingWebhook { Id = eventId, EventType = eventType });
        await SaveProcessed(eventId, ct);
    }

    private async Task SaveProcessed(string eventId, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Delivered twice at once: the other delivery already applied it.
            db.ClearTracking();
            if (!await db.ProcessedBillingWebhooks.AsNoTracking().AnyAsync(x => x.Id == eventId, ct)) throw;
        }
    }

    /// <summary>
    /// A renewal the card did not pay: the owner is told in the app and by e-mail, with the Asaas invoice to pay it with
    /// another card or Pix before the grace days end. Once per charge.
    /// </summary>
    private async Task NotifyOverdue(BillingCheckout checkout, AsaasPayment payment, CancellationToken ct)
    {
        var key = LifecycleEmails.Overdue(payment.Id);
        var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
        var until = BillingRules.AccessUntil(business.TrialEndsAt, business.PaidThrough, business.BonusUntil);
        var deadline = until is { } date ? $" até {date.ToLocalBrazil():dd/MM}" : "";
        var message = $"Não conseguimos cobrar a renovação de R$ {payment.Value.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))} do seu plano. Pague{deadline} para não perder o acesso.";
        if (!await db.AppNotifications.AnyAsync(x => x.DedupKey == key, ct))
        {
            db.AppNotifications.Add(new AppNotification
            {
                BusinessId = checkout.BusinessId,
                Type = AppNotificationType.SubscriptionPaymentFailed,
                Title = "Pagamento do plano não aprovado",
                Message = message,
                Link = "/app/plan",
                DedupKey = key
            });
            await db.SaveChangesAsync(ct);
        }
        if (await db.BusinessEmails.AnyAsync(x => x.BusinessId == checkout.BusinessId && x.Kind == key, ct)) return;
        var owner = await db.Users.AsNoTracking().Where(x => x.Id == business.OwnerId).Select(x => new { x.Email, x.Name }).SingleAsync(ct);
        var pay = payment.InvoiceUrl is { } invoice ? $"Pague por este link, com outro cartão ou no Pix:\n{invoice}" : "Abra o Orçaí em Plano e IA para pagar.";
        try
        {
            await email.Send(owner.Email, "Não conseguimos cobrar seu plano do Orçaí",
                $"Olá, {owner.Name.Split(' ')[0]}!\n\n{message}\n\n{pay}\n\nSe o cartão foi trocado ou venceu, você também pode cancelar a renovação e assinar de novo com o cartão novo.\n\nEquipe Orçaí", ct);
            db.BusinessEmails.Add(new BusinessEmail { BusinessId = checkout.BusinessId, Kind = key });
            await db.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not DbUpdateException)
        {
            logger.LogWarning(exception, "Overdue e-mail for payment {PaymentId} was not sent.", payment.Id);
        }
    }

    private Task<bool> OwnerIsAdmin(Guid ownerId, CancellationToken ct) =>
        db.Users.AsNoTracking().AnyAsync(x => x.Id == ownerId && x.IsAdmin, ct);

    /// <summary>A recurring card checkout whose Asaas subscription has not been cancelled.</summary>
    private Task<BillingCheckout?> ActiveRecurrence(CancellationToken ct) =>
        db.BillingCheckouts.Where(x => x.Method == BillingMethod.Card && x.Status == BillingCheckoutStatus.Paid && x.ProviderSubscriptionId != null)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);

    private async Task<BillingCheckout?> FindCheckout(AsaasPayment payment, CancellationToken ct)
    {
        var all = db.BillingCheckouts.IgnoreQueryFilters();
        if (payment.CheckoutSession is { } session && await Scoped(all.Where(x => x.ProviderCheckoutId == session), ct) is { } bySession) return bySession;
        if (Guid.TryParse(payment.ExternalReference, out var reference) && await Scoped(all.Where(x => x.Id == reference), ct) is { } byReference) return byReference;
        return payment.Subscription is { } subscription ? await Scoped(all.Where(x => x.ProviderSubscriptionId == subscription).OrderBy(x => x.CreatedAt), ct) : null;
    }

    /// <summary>Webhooks arrive without a user: the request is scoped to the checkout's business before any write.</summary>
    private async Task<BillingCheckout?> Scoped(IQueryable<BillingCheckout> query, CancellationToken ct)
    {
        var businessId = await query.Select(x => (Guid?)x.BusinessId).FirstOrDefaultAsync(ct);
        if (businessId == null) return null;
        if (tenant.BusinessId != null && tenant.BusinessId != businessId) throw new UnauthorizedAccessException("Checkout de outra empresa.");
        tenant.BusinessId = businessId;
        return await query.FirstAsync(ct);
    }

    private async Task Apply(BillingCheckout checkout, AsaasPayment payment, CancellationToken ct)
    {
        var card = checkout.Method == BillingMethod.Card;
        var belongs = payment.CheckoutSession != null && payment.CheckoutSession == checkout.ProviderCheckoutId
            || payment.ExternalReference == checkout.Id.ToString()
            || card && payment.Subscription != null && payment.Subscription == checkout.ProviderSubscriptionId;
        if (!belongs || payment.Value != asaas.ChargeAmount(checkout.Amount) || payment.BillingType != (card ? "CREDIT_CARD" : "PIX"))
            throw new AsaasException($"A cobrança {payment.Id} não corresponde ao checkout {checkout.Id}.");
        if (checkout.ProviderCustomerId is { } customer && customer != payment.Customer)
            throw new AsaasException($"O pagador da cobrança {payment.Id} não corresponde ao checkout.");
        if (card)
        {
            if (payment.Subscription == null || checkout.ProviderSubscriptionId is { } expected && expected != payment.Subscription)
                throw new AsaasException($"A cobrança {payment.Id} não pertence à assinatura do checkout.");
            var details = await asaas.Subscription(payment.Subscription, ct);
            if (details.Customer != payment.Customer || details.Value != payment.Value || details.BillingType != "CREDIT_CARD"
                || details.Cycle != BillingRules.AsaasCycle(checkout.Months))
                throw new AsaasException($"A assinatura {details.Id} diverge do checkout {checkout.Id}.");
            checkout.ProviderSubscriptionId = payment.Subscription;
            if (details.Deleted || details.Status != "ACTIVE") checkout.Status = BillingCheckoutStatus.Cancelled;
        }
        checkout.ProviderCustomerId ??= payment.Customer;

        var record = await db.BillingPayments.SingleOrDefaultAsync(x => x.ProviderPaymentId == payment.Id, ct);
        if (record != null && record.CheckoutId != checkout.Id) throw new AsaasException($"A cobrança {payment.Id} já pertence a outro checkout.");
        if (record == null)
        {
            // Card: each charge covers its period from the due date. Pix: the period starts where the paid one ends.
            var start = card ? BrazilMidnight(payment.DueDate) : checkout.CycleStartsAt;
            record = new BillingPayment
            {
                BusinessId = checkout.BusinessId,
                ProviderPaymentId = payment.Id,
                CheckoutId = checkout.Id,
                Amount = payment.Value,
                CoverageStartsAt = start,
                CoverageEndsAt = start.AddMonths(checkout.Months)
            };
            db.BillingPayments.Add(record);
        }
        record.Status = payment.Deleted ? "DELETED" : payment.Status;
        record.PaidAt = payment.PaymentDate is { } paid ? BrazilMidnight(paid) : null;
        if (record.IsPaid && record.PaidAt == null) throw new AsaasException($"A cobrança {payment.Id} foi confirmada sem data de pagamento.");
        if (record.IsPaid && checkout.Status is BillingCheckoutStatus.Pending or BillingCheckoutStatus.Creating or BillingCheckoutStatus.Expired)
        {
            checkout.Status = BillingCheckoutStatus.Paid;
            checkout.PaidAt ??= record.PaidAt;
        }
        checkout.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        // Refunds and chargebacks take the month back, so the paid period is always recomputed from the confirmed charges.
        var business = await db.Businesses.SingleAsync(ct);
        var paidThrough = await db.BillingPayments.Where(x => x.Status == "CONFIRMED" || x.Status == "RECEIVED" || x.Status == "RECEIVED_IN_CASH")
            .MaxAsync(x => (DateTime?)x.CoverageEndsAt, ct);
        var changed = business.PaidThrough != paidThrough;
        business.PaidThrough = paidThrough;
        if (record.IsPaid)
        {
            changed |= business.PlanCode != checkout.PlanCode || business.TrialEndsAt == null;
            business.PlanCode = checkout.PlanCode;
            // An account without a time limit that starts paying enters the paid regime.
            business.TrialEndsAt ??= DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        if (changed) await invalidation.Entry(CacheEntries.UserAccess(business.OwnerId));
        // The platform's own CRM: the business's opportunity is won once it pays.
        if (record.IsPaid) await platformClients.Paid(business.Id, ct);
    }

    private static DateTime BrazilMidnight(DateOnly date) =>
        new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).UtcDateTime;

    private static string? Text(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

internal static class BrazilTime
{
    public static DateTime ToLocalBrazil(this DateTime utc) => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(utc, "America/Sao_Paulo");
}
