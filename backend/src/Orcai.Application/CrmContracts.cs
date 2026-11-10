using FluentValidation;
using Orcai.Domain;
namespace Orcai.Application;

public record LeadRequest(Guid CustomerId, string Title, LeadStage Stage, decimal? EstimatedValue, string? Source, string? Notes, string? NextAction = null, DateTimeOffset? NextActionDueAt = null);
public record LeadStageRequest(LeadStage Stage, string? LostReason);
public record LeadTaskRequest(string? NextAction, DateTimeOffset? DueAt, LeadTaskStatus Status);
public record AppointmentRequest(Guid? CustomerId, string Title, AppointmentType Type, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Location, string? Notes);
public record AppointmentStatusRequest(AppointmentStatus Status);
public record ConversationMessageRequest(MessageDirection Direction, MessageChannel Channel, string Text, DateTimeOffset? OccurredAt);
public record NotificationReadRequest(bool IsRead);

public sealed class LeadValidator : AbstractValidator<LeadRequest>
{
    public LeadValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("Selecione um cliente.");
        RuleFor(x => x.Title).NotEmpty().WithMessage("Descreva o que o cliente procura.").MaximumLength(160);
        RuleFor(x => x.Stage).IsInEnum();
        RuleFor(x => x.EstimatedValue).InclusiveBetween(0, 999999999m).PrecisionScale(18, 2, true);
        RuleFor(x => x.Source).MaximumLength(80);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.NextAction).MaximumLength(240);
    }
}
public sealed class LeadTaskValidator : AbstractValidator<LeadTaskRequest>
{
    public LeadTaskValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.NextAction).MaximumLength(240);
        RuleFor(x => x.NextAction).NotEmpty().When(x => x.Status != LeadTaskStatus.None).WithMessage("Descreva a próxima ação.");
    }
}
public sealed class AppointmentValidator : AbstractValidator<AppointmentRequest>
{
    public AppointmentValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage("Informe o título do compromisso.").MaximumLength(160);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.EndsAt).GreaterThan(x => x.StartsAt).WithMessage("O término deve ser depois do início.");
        RuleFor(x => x).Must(x => x.EndsAt - x.StartsAt <= TimeSpan.FromHours(24)).WithName("EndsAt").WithMessage("Um compromisso pode durar até 24 horas.");
        RuleFor(x => x.Location).MaximumLength(240);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}
public sealed class ConversationMessageValidator : AbstractValidator<ConversationMessageRequest>
{
    public ConversationMessageValidator()
    {
        RuleFor(x => x.Direction).IsInEnum().NotEqual(MessageDirection.Event).WithMessage("Tipo de registro inválido.");
        RuleFor(x => x.Channel).IsInEnum().NotEqual(MessageChannel.System).WithMessage("Canal inválido.");
        RuleFor(x => x.Text).NotEmpty().WithMessage("Escreva a mensagem.").MaximumLength(2000);
        RuleFor(x => x.OccurredAt).LessThanOrEqualTo(_ => DateTimeOffset.UtcNow.AddMinutes(5)).WithMessage("A data não pode estar no futuro.");
    }
}
