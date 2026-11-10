using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api.Utils;

/// <summary>
/// Asaas API v3, same account and settings as ClinicOS (section "Asaas"). Each product registers its own webhook URL;
/// both receive every event of the account and ignore the ones they do not know.
/// </summary>
public sealed class AsaasClient(HttpClient http, IConfiguration configuration) : IAsaasClient
{
    private bool Enabled => configuration.GetValue<bool>("Asaas:Enabled");
    private bool Sandbox => configuration["Asaas:Environment"] != "Live";
    private string? ApiKey => configuration["Asaas:ApiKey"];
    private string? WebhookToken => configuration["Asaas:WebhookToken"];
    private decimal? AmountOverride => configuration.GetValue<decimal?>("Asaas:CheckoutAmountOverride");

    /// <summary>Asaas redirects the payer back here, so it has to be a public HTTPS address.</summary>
    private Uri? Portal => Uri.TryCreate((configuration["Asaas:PortalUrl"] is { Length: > 0 } portal ? portal : configuration["Frontend:Origin"])?.TrimEnd('/'),
        UriKind.Absolute, out var uri) && uri.Scheme == "https" && !uri.IsLoopback && uri.UserInfo == "" && uri.Query == "" ? uri : null;

    public bool IsConfigured => Enabled && configuration["Asaas:Environment"] is "Sandbox" or "Live"
        && !string.IsNullOrWhiteSpace(ApiKey) && WebhookToken is { Length: >= 32 } && Portal != null;

    public decimal ChargeAmount(decimal planPrice)
    {
        if (AmountOverride is not { } amount) return planPrice;
        if (!Sandbox) throw new AsaasException("Asaas:CheckoutAmountOverride só pode ser usado no Sandbox.");
        if (amount < BillingRules.MinimumAmount || decimal.Round(amount, 2) != amount)
            throw new AsaasException($"Asaas:CheckoutAmountOverride deve ter duas casas e ser de pelo menos {BillingRules.MinimumAmount:0.00}.");
        return amount;
    }

    public bool VerifyWebhook(string? token) =>
        IsConfigured && token is { Length: >= 32 and <= 512 }
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(token)), SHA256.HashData(Encoding.UTF8.GetBytes(WebhookToken!)));

    public async Task<AsaasCheckoutSession> CreateCheckout(BillingCheckout checkout, string planName, CancellationToken ct)
    {
        var back = Portal!.ToString().TrimEnd('/') + "/app/plan#payment=";
        var card = checkout.Method == BillingMethod.Card;
        var annual = checkout.Months == BillingRules.AnnualMonths;
        var reference = checkout.Id.ToString();
        var payload = new
        {
            billingTypes = new[] { card ? "CREDIT_CARD" : "PIX" },
            chargeTypes = new[] { card ? "RECURRENT" : "DETACHED" },
            minutesToExpire = 60,
            externalReference = reference,
            callback = new { successUrl = back + "return", cancelUrl = back + "cancel", expiredUrl = back + "expired" },
            items = new[]
            {
                new { name = $"Orçaí - {planName}{(annual ? " (anual)" : "")}",
                    description = (card, annual) switch
                    {
                        (true, true) => $"Assinatura anual do plano {planName}",
                        (true, false) => $"Assinatura mensal do plano {planName}",
                        (false, true) => $"12 meses do plano {planName}",
                        _ => $"1 mês do plano {planName}"
                    },
                    quantity = 1, value = ChargeAmount(checkout.Amount), externalReference = reference }
            },
            subscription = card
                ? new { cycle = annual ? "YEARLY" : "MONTHLY", nextDueDate = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }
                : null
        };
        using var result = await Send(HttpMethod.Post, "checkouts", payload, ct);
        var id = Required(result.RootElement, "id");
        if (!Guid.TryParse(id, out _)) throw new AsaasException("Identificador de checkout Asaas inválido.");
        return new AsaasCheckoutSession(id, $"https://{(Sandbox ? "sandbox.asaas.com" : "asaas.com")}/checkoutSession/show?id={Uri.EscapeDataString(id)}");
    }

    public Task<IReadOnlyList<AsaasPayment>> CheckoutPayments(string checkoutId, CancellationToken ct) => Payments("checkoutSession", checkoutId, ct);
    public Task<IReadOnlyList<AsaasPayment>> SubscriptionPayments(string subscriptionId, CancellationToken ct) => Payments("subscription", subscriptionId, ct);

    public async Task<AsaasPayment> Payment(string paymentId, CancellationToken ct)
    {
        using var result = await Send(HttpMethod.Get, $"payments/{Uri.EscapeDataString(paymentId)}", null, ct);
        var payment = ParsePayment(result.RootElement);
        return payment.Id == paymentId ? payment : throw new AsaasException("Cobrança Asaas divergente.");
    }

    public async Task<AsaasSubscription> Subscription(string subscriptionId, CancellationToken ct)
    {
        using var result = await Send(HttpMethod.Get, $"subscriptions/{Uri.EscapeDataString(subscriptionId)}", null, ct);
        var root = result.RootElement;
        var id = Required(root, "id");
        if (id != subscriptionId) throw new AsaasException("Assinatura Asaas divergente.");
        return new AsaasSubscription(id, Required(root, "customer"), Required(root, "status"), Required(root, "billingType"),
            Required(root, "cycle"), RequiredDecimal(root, "value"), root.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True);
    }

    public async Task CancelSubscription(string subscriptionId, CancellationToken ct)
    {
        using var result = await Send(HttpMethod.Delete, $"subscriptions/{Uri.EscapeDataString(subscriptionId)}", null, ct);
        if (!(result.RootElement.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True))
            throw new AsaasException("O Asaas não confirmou o cancelamento da assinatura.");
    }

    public bool QuotePaymentsEnabled => IsConfigured && configuration.GetValue<bool>("Asaas:QuotePaymentsEnabled");

    public async Task<AsaasSubaccount> CreateSubaccount(PaymentAccountRequest r, CancellationToken ct)
    {
        var document = PaymentAccountValidator.Digits(r.CpfCnpj);
        using var result = await Send(HttpMethod.Post, "accounts", new
        {
            name = r.Name.Trim(),
            email = r.Email.Trim(),
            cpfCnpj = document,
            birthDate = document.Length == 11 ? r.BirthDate : null,
            companyType = document.Length == 14 ? r.CompanyType : null,
            mobilePhone = PaymentAccountValidator.Digits(r.MobilePhone),
            address = r.Address.Trim(),
            addressNumber = r.AddressNumber.Trim(),
            complement = string.IsNullOrWhiteSpace(r.Complement) ? null : r.Complement.Trim(),
            province = r.Province.Trim(),
            postalCode = PaymentAccountValidator.Digits(r.PostalCode),
            incomeValue = r.IncomeValue
        }, ct);
        var root = result.RootElement;
        return new AsaasSubaccount(Required(root, "id"), Required(root, "walletId"),
            Text(root, "apiKey") is { Length: > 0 } key ? key : throw new AsaasException("O Asaas não devolveu a chave da subconta."));
    }

    public async Task<AsaasSubaccountStatus> SubaccountStatus(string subaccountApiKey, CancellationToken ct)
    {
        using var status = await Send(HttpMethod.Get, "myAccount/status", null, ct, subaccountApiKey);
        var general = Text(status.RootElement, "general") ?? "PENDING";
        var links = new List<string>();
        if (general != "APPROVED")
        {
            using var documents = await Send(HttpMethod.Get, "myAccount/documents", null, ct, subaccountApiKey);
            if (documents.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                foreach (var item in data.EnumerateArray())
                    if (Text(item, "status") != "APPROVED" && Text(item, "onboardingUrl") is { } url
                        && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" && !links.Contains(url))
                        links.Add(url);
        }
        return new AsaasSubaccountStatus(general, links);
    }

    public async Task<AsaasCheckoutSession> CreateQuoteCheckout(QuoteCheckoutRequest r, CancellationToken ct)
    {
        var reference = QuotePayments.Reference(r.ChargeId);
        var payload = new
        {
            billingTypes = new[] { "PIX", "CREDIT_CARD" },
            chargeTypes = new[] { "DETACHED" },
            minutesToExpire = 60,
            externalReference = reference,
            callback = new { successUrl = r.ReturnUrl + "#pagamento=ok", cancelUrl = r.ReturnUrl, expiredUrl = r.ReturnUrl },
            items = new[] { new { name = $"Orçamento {r.QuoteNumber}", description = r.BusinessName, quantity = 1, value = r.Amount, externalReference = reference } },
            splits = new[] { new { walletId = r.WalletId, percentualValue = r.BusinessSharePercent } }
        };
        using var result = await Send(HttpMethod.Post, "checkouts", payload, ct);
        var id = Required(result.RootElement, "id");
        if (!Guid.TryParse(id, out _)) throw new AsaasException("Identificador de checkout Asaas inválido.");
        return new AsaasCheckoutSession(id, $"https://{(Sandbox ? "sandbox.asaas.com" : "asaas.com")}/checkoutSession/show?id={Uri.EscapeDataString(id)}");
    }

    public async Task<AsaasPayment> RefundPayment(string paymentId, CancellationToken ct)
    {
        using var result = await Send(HttpMethod.Post, $"payments/{Uri.EscapeDataString(paymentId)}/refund",
            new { description = "Direito de arrependimento (CDC art. 49) - Orçaí" }, ct);
        var payment = ParsePayment(result.RootElement);
        return payment.Id == paymentId ? payment : throw new AsaasException("Estorno Asaas divergente.");
    }

    private async Task<IReadOnlyList<AsaasPayment>> Payments(string filter, string id, CancellationToken ct)
    {
        var payments = new List<AsaasPayment>();
        for (var offset = 0; ; )
        {
            using var result = await Send(HttpMethod.Get, $"payments?{filter}={Uri.EscapeDataString(id)}&limit=100&offset={offset}", null, ct);
            var root = result.RootElement;
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array
                || !root.TryGetProperty("hasMore", out var more) || more.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new AsaasException("Lista de cobranças Asaas inválida.");
            foreach (var item in data.EnumerateArray()) payments.Add(ParsePayment(item));
            if (!more.GetBoolean()) return payments;
            if (data.GetArrayLength() == 0 || offset >= 10_000) throw new AsaasException("Lista de cobranças Asaas incompleta.");
            offset += data.GetArrayLength();
        }
    }

    /// <summary>Calls the API with the platform key, or with a subaccount's key to read that subaccount.</summary>
    private async Task<JsonDocument> Send(HttpMethod method, string path, object? payload, CancellationToken ct, string? apiKey = null)
    {
        if (!IsConfigured) throw new AsaasException("Pagamento online não configurado.");
        using var request = new HttpRequestMessage(method, $"https://{(Sandbox ? "api-sandbox.asaas.com" : "api.asaas.com")}/v3/{path}");
        request.Headers.Add("access_token", apiKey ?? ApiKey);
        request.Headers.UserAgent.ParseAdd("Orcai/1.0");
        if (payload != null) request.Content = JsonContent.Create(payload);
        try
        {
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) throw new AsaasException($"O Asaas recusou a operação (HTTP {(int)response.StatusCode}){ErrorDescription(body)}.");
            return JsonDocument.Parse(body);
        }
        catch (JsonException exception) { throw new AsaasException("Resposta Asaas inválida.", exception); }
        catch (HttpRequestException exception) { throw new AsaasException("Falha de conexão com o Asaas.", exception); }
        catch (TaskCanceledException exception) when (!ct.IsCancellationRequested) { throw new AsaasException("O Asaas não respondeu a tempo.", exception); }
    }

    /// <summary>Asaas answers {"errors":[{"code","description"}]}; the description says why.</summary>
    private static string ErrorDescription(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0
                && Text(errors[0], "description") is { Length: > 0 } description ? ": " + (description.Length > 300 ? description[..300] : description) : "";
        }
        catch (JsonException) { return ""; }
    }

    private static AsaasPayment ParsePayment(JsonElement root) => new(
        Required(root, "id"), Text(root, "checkoutSession"), Required(root, "customer"), Text(root, "subscription"), Text(root, "externalReference"),
        Required(root, "billingType"), Required(root, "status"), RequiredDecimal(root, "value"), Date(Required(root, "dueDate")),
        (Text(root, "paymentDate") ?? Text(root, "clientPaymentDate") ?? Text(root, "confirmedDate")) is { } paid ? Date(paid) : null,
        root.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True,
        Text(root, "invoiceUrl") is { } invoice && Uri.TryCreate(invoice, UriKind.Absolute, out var url) && url.Scheme == "https" ? invoice : null);

    private static DateOnly Date(string text) =>
        DateOnly.TryParseExact(text.Length > 10 ? text[..10] : text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date : throw new AsaasException("Data Asaas inválida.");
    private static string Required(JsonElement root, string name) =>
        Text(root, name) is { Length: > 0 and <= 200 } value ? value : throw new AsaasException("Resposta Asaas incompleta.");
    private static decimal RequiredDecimal(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)
            ? number : throw new AsaasException("Valor Asaas inválido.");
    private static string? Text(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
