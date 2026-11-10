using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>The business's Asaas subaccount, which receives what its customers pay through the quote link.</summary>
public sealed class PaymentAccountService(IApplicationDbContext db, ICurrentTenant tenant, IAsaasClient asaas, ITokenProtector protector,
    IValidator<PaymentAccountRequest> validator, INotificationContext notifications, ILogger<PaymentAccountService> logger) : ServiceBase(notifications), IPaymentAccountService
{
    /// <summary>Approval is checked at most every few minutes while it is pending.</summary>
    private static readonly TimeSpan RecheckAfter = TimeSpan.FromMinutes(5);

    public Task<ServiceResult> Get(CancellationToken ct) => Execute(async () =>
        {
            if (!asaas.QuotePaymentsEnabled) return Ok(new { Available = false, Account = (object?)null });
            var account = await db.PaymentAccounts.SingleOrDefaultAsync(ct);
            IReadOnlyList<string> links = [];
            if (account != null && account.Status != PaymentAccountStatus.Approved && (account.CheckedAt == null || account.CheckedAt < DateTime.UtcNow - RecheckAfter))
            {
                try
                {
                    var status = await asaas.SubaccountStatus(protector.Unprotect(account.ApiKey), ct);
                    account.Status = status.General switch
                    {
                        "APPROVED" => PaymentAccountStatus.Approved,
                        "REJECTED" => PaymentAccountStatus.Rejected,
                        _ => PaymentAccountStatus.Pending
                    };
                    links = status.DocumentLinks;
                    account.CheckedAt = DateTime.UtcNow;
                    account.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                }
                catch (AsaasException exception)
                {
                    logger.LogWarning(exception, "Asaas subaccount status of business {BusinessId} could not be read.", tenant.BusinessId);
                }
            }
            return Ok(new
            {
                Available = true,
                Account = account == null ? null : new { account.Status, DocumentLinks = links, account.CheckedAt }
            });
        });

    public Task<ServiceResult> Create(PaymentAccountRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            if (!asaas.QuotePaymentsEnabled) return Reject("O recebimento pelo Orçaí ainda não está disponível.", NotificationKind.Conflict);
            if (!protector.IsConfigured) return Reject("O recebimento pelo Orçaí não está configurado neste ambiente.", NotificationKind.Conflict);
            if (!await Validate(validator, r, ct)) return Invalid();
            if (await db.PaymentAccounts.AnyAsync(ct)) return Reject("Sua conta de recebimento já foi criada.", NotificationKind.Conflict);
            AsaasSubaccount created;
            try { created = await asaas.CreateSubaccount(r, ct); }
            catch (AsaasException exception)
            {
                logger.LogWarning(exception, "Asaas subaccount of business {BusinessId} could not be created.", businessId);
                // Asaas explains what is wrong (document already in use, invalid postal code...); its message goes to the owner.
                return Reject(exception.Message.StartsWith("O Asaas recusou", StringComparison.Ordinal) ? exception.Message : "Não foi possível criar a conta de recebimento agora. Tente de novo em alguns minutos.", NotificationKind.Conflict);
            }
            db.PaymentAccounts.Add(new PaymentAccount
            {
                BusinessId = businessId,
                ProviderAccountId = created.Id,
                WalletId = created.WalletId,
                ApiKey = protector.Protect(created.ApiKey)
            });
            await db.SaveChangesAsync(ct);
            return await Get(ct);
        });
}
