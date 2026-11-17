using System.Text.Json;
using Orcai.Domain;
namespace Orcai.Application;

/// <summary>
/// Method is "card" (recurrence) or "pix" (one period). Period is "monthly" (default), "semiannual" (six months) or "annual"
/// (twelve months), the longer ones with the plan's discount and only on plans that offer them.
/// </summary>
public record StartCheckoutRequest(string PlanCode, string Method, string? Period = null);
/// <summary>Action is "trial" (7 more days from now) or "unlimited" (no time limit, e.g. courtesy accounts).</summary>
public record BusinessAccessRequest(string Action);

public record AsaasCheckoutSession(string Id, string Url);
public record AsaasPayment(string Id, string? CheckoutSession, string Customer, string? Subscription, string? ExternalReference,
    string BillingType, string Status, decimal Value, DateOnly DueDate, DateOnly? PaymentDate, bool Deleted, string? InvoiceUrl = null);
public record AsaasSubscription(string Id, string Customer, string Status, string BillingType, string Cycle, decimal Value, bool Deleted);

public sealed class AsaasException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Asaas API v3. Card and payer data are typed on the hosted checkout page and never reach Orçaí.</summary>
public interface IAsaasClient
{
    bool IsConfigured { get; }
    /// <summary>The value actually charged: the plan price, or the sandbox test override.</summary>
    decimal ChargeAmount(decimal planPrice);
    bool VerifyWebhook(string? token);
    Task<AsaasCheckoutSession> CreateCheckout(BillingCheckout checkout, string planName, CancellationToken ct);
    Task<IReadOnlyList<AsaasPayment>> CheckoutPayments(string checkoutId, CancellationToken ct);
    Task<IReadOnlyList<AsaasPayment>> SubscriptionPayments(string subscriptionId, CancellationToken ct);
    Task<AsaasPayment> Payment(string paymentId, CancellationToken ct);
    Task<AsaasSubscription> Subscription(string subscriptionId, CancellationToken ct);
    Task CancelSubscription(string subscriptionId, CancellationToken ct);
    /// <summary>Full refund of a confirmed card or Pix charge. Returns the charge as Asaas reports it afterwards.</summary>
    Task<AsaasPayment> RefundPayment(string paymentId, CancellationToken ct);
    /// <summary>Quote payments: online payment for the businesses' customers is offered (Asaas:QuotePaymentsEnabled).</summary>
    bool QuotePaymentsEnabled { get; }
    Task<AsaasSubaccount> CreateSubaccount(PaymentAccountRequest request, CancellationToken ct);
    Task<AsaasSubaccountStatus> SubaccountStatus(string subaccountApiKey, CancellationToken ct);
    /// <summary>Hosted checkout for a quote: Pix or card, with the net value split to the business's wallet.</summary>
    Task<AsaasCheckoutSession> CreateQuoteCheckout(QuoteCheckoutRequest request, CancellationToken ct);
}

public interface IBillingService
{
    Task<ServiceResult> Overview(CancellationToken ct);
    Task<ServiceResult> Start(StartCheckoutRequest r, CancellationToken ct);
    /// <summary>Reconciles the latest checkout through the API, for when the user returns before the webhook arrives.</summary>
    Task<ServiceResult> Sync(CancellationToken ct);
    Task<ServiceResult> CancelSubscription(CancellationToken ct);
    /// <summary>Right of withdrawal: within 7 days of a purchase, cancels it and refunds everything it charged.</summary>
    Task<ServiceResult> Withdraw(CancellationToken ct);
    /// <summary>The Asaas account is shared with other products: events for other systems are acknowledged and ignored.</summary>
    Task ProcessWebhook(JsonElement payload, CancellationToken ct);
}
