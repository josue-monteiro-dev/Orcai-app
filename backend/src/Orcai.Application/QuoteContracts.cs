using FluentValidation;
using Orcai.Domain;
namespace Orcai.Application;

/// <param name="SaveToCatalog">For an item typed by hand: also keeps it in the catalog, for the next quotes.</param>
public record QuoteItemRequest(Guid? ProductServiceId, string Description, decimal Quantity, decimal UnitPrice, decimal Discount, bool SaveToCatalog = false);
public record QuoteRequest(Guid CustomerId, DateOnly ExpirationDate, decimal Discount, string? Notes, List<QuoteItemRequest> Items,
    string? Title = null, int? DeliveryDays = null, decimal Shipping = 0, string? Terms = null, string? InternalNotes = null, bool HideItemPrices = false);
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
        RuleFor(x => x.Title).MaximumLength(160);
        RuleFor(x => x.DeliveryDays).InclusiveBetween(0, 3650);
        RuleFor(x => x.Shipping).InclusiveBetween(0, 999999999m).PrecisionScale(18, 2, true);
        RuleFor(x => x.Terms).MaximumLength(2000);
        RuleFor(x => x.InternalNotes).MaximumLength(2000);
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
