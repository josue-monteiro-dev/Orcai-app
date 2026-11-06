using FluentValidation;
using Orcai.Domain;
namespace Orcai.Application;

public record QuoteItemRequest(Guid? ProductServiceId, string Description, decimal Quantity, decimal UnitPrice, decimal Discount);
public record QuoteRequest(Guid CustomerId, DateOnly ExpirationDate, decimal Discount, string? Notes, List<QuoteItemRequest> Items);
public record QuoteRenewRequest(DateOnly ExpirationDate);
public record ChargeRequest(Guid QuoteId, DateOnly DueDate);
public record PaymentRequest(PaymentMethod PaymentMethod);
public sealed class QuoteValidator : AbstractValidator<QuoteRequest>
{
    public QuoteValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.ExpirationDate).GreaterThanOrEqualTo(_ => BusinessDate.Today).LessThanOrEqualTo(_ => BusinessDate.Today.AddYears(5));
        RuleFor(x => x.Discount).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Items).NotNull().Must(x => x is { Count: > 0 and <= 100 }).WithMessage("Inclua de 1 a 100 itens.");
        RuleForEach(x => x.Items).NotNull().SetValidator(new QuoteItemValidator());
    }
}
public sealed class QuoteItemValidator : AbstractValidator<QuoteItemRequest>
{
    public QuoteItemValidator()
    {
        RuleFor(x => x.Description).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Quantity).GreaterThan(0).LessThanOrEqualTo(1000000).PrecisionScale(18, 4, true);
        RuleFor(x => x.UnitPrice).InclusiveBetween(0, 999999999m).PrecisionScale(18, 2, true);
        RuleFor(x => x.Discount).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
    }
}
