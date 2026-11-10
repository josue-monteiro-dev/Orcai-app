using System.Text.Json;
using FluentValidation;
using Orcai.Domain;
namespace Orcai.Application;

public sealed record AiMessage(string Role, string Text);
public sealed record AiTool(string Name, string Description, object Parameters);
public sealed record AiRequest(string Model, string Instructions, IReadOnlyList<AiMessage> Input, IReadOnlyList<AiTool>? Tools = null, int MaxOutputTokens = 2000);
public sealed record AiToolCall(string Name, string Arguments);
public sealed record AiUsage(string Model, int InputTokens, int CachedInputTokens, int OutputTokens);
public sealed record AiResponse(string? Text, AiToolCall? ToolCall, AiUsage Usage);
public sealed class AiUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
public interface IAiClient
{
    bool IsConfigured { get; }
    Task<AiResponse> Complete(AiRequest request, CancellationToken ct);
}

public sealed class WhatsAppSendException(string message, bool windowClosed = false, Exception? inner = null) : Exception(message, inner)
{
    public bool WindowClosed { get; } = windowClosed;
}
public interface IWhatsAppClient
{
    /// <summary>Confirms the token can use this number and returns the number shown to customers.</summary>
    Task<string?> Verify(string phoneNumberId, string token, CancellationToken ct);
    /// <summary>Sends a free-form text, allowed only inside the 24-hour window. Returns the Meta message id.</summary>
    Task<string?> SendText(string phoneNumberId, string token, string to, string text, CancellationToken ct);
}
public interface ITokenProtector
{
    bool IsConfigured { get; }
    string Protect(string token);
    string Unprotect(string protectedToken);
}
/// <summary>Environment settings: differ per deployment, so they stay out of the shared database.</summary>
public interface IIntegrationSettings
{
    string PublicBaseUrl { get; }
}

public record QuoteMessageRequest(string? Tone);
public record WhatsAppConnectionRequest(string PhoneNumberId, string? AccessToken, bool AgentEnabled, string? AgentInstructions);
public record WhatsAppSendRequest(string Text);
public record BusinessPlanRequest(string PlanCode);

public sealed class WhatsAppConnectionValidator : AbstractValidator<WhatsAppConnectionRequest>
{
    public WhatsAppConnectionValidator()
    {
        RuleFor(x => x.PhoneNumberId).NotEmpty().WithMessage("Informe o ID do número.").MaximumLength(64).Matches("^[0-9]+$").WithMessage("O ID do número tem apenas dígitos.");
        RuleFor(x => x.AccessToken).MaximumLength(1024);
        RuleFor(x => x.AgentInstructions).MaximumLength(2000);
    }
}

public interface IPlanService
{
    Task<ServiceResult> Overview(CancellationToken ct);
}
public interface IQuoteMessageService
{
    Task<ServiceResult> Generate(Guid quoteId, QuoteMessageRequest r, CancellationToken ct);
}
public interface IWhatsAppService
{
    Task<ServiceResult> SaveConnection(WhatsAppConnectionRequest r, CancellationToken ct);
    Task<ServiceResult> DeleteConnection(CancellationToken ct);
    Task<ServiceResult> Send(Guid customerId, WhatsAppSendRequest r, CancellationToken ct);
    Task<ServiceResult> SetAgentPaused(Guid customerId, bool paused, CancellationToken ct);
    Task AcceptWebhook(JsonElement root, CancellationToken ct);
}
public interface IAgentInbox
{
    /// <summary>Answers the conversations that are ready. Returns how many were handled.</summary>
    Task<int> ProcessDue(CancellationToken ct);
}
public record UserBlockRequest(bool Blocked);
/// <summary>What the platform admin can correct in an account: the person's name and e-mail and the business profile.</summary>
public record AdminAccountRequest(string Name, string Email, string? BusinessName, string? Document, string? BusinessEmail, string? Phone, string? WhatsApp, string? Address);
public sealed class AdminAccountValidator : AbstractValidator<AdminAccountRequest>
{
    public AdminAccountValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.BusinessName).MaximumLength(160);
        RuleFor(x => x.Document).MaximumLength(30);
        RuleFor(x => x.BusinessEmail).EmailAddress().MaximumLength(254).When(x => !string.IsNullOrEmpty(x.BusinessEmail));
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.WhatsApp).MaximumLength(30);
        RuleFor(x => x.Address).MaximumLength(500);
    }
}
public interface IAdminService
{
    /// <summary>Page size is 10 to 100 (default 25).</summary>
    Task<ServiceResult> Users(string? search, int page, int pageSize, CancellationToken ct);
    Task<ServiceResult> UpdateAccount(Guid userId, AdminAccountRequest r, CancellationToken ct);
    /// <summary>Platform indicators: paying businesses, monthly recurring revenue, trials, conversion, churn and referrals.</summary>
    Task<ServiceResult> Metrics(CancellationToken ct);
    Task<ServiceResult> SetBlocked(Guid userId, UserBlockRequest r, CancellationToken ct);
    Task<ServiceResult> Usage(DateOnly? month, CancellationToken ct);
    Task<ServiceResult> SetPlan(Guid businessId, BusinessPlanRequest r, CancellationToken ct);
    Task<ServiceResult> SetAccess(Guid businessId, BusinessAccessRequest r, CancellationToken ct);
}
