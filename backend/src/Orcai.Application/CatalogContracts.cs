using FluentValidation;
namespace Orcai.Application;

public record CustomerRequest(string Name, string? Document, string? Email, string? Phone, string? WhatsApp, string? Address, string? Notes);
public record ProductRequest(string Name, string? Description, string Unit, decimal UnitPrice, bool Active = true);
public sealed class CustomerValidator : AbstractValidator<CustomerRequest>
{
    public CustomerValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Document).MaximumLength(30);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(254).When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.Phone).MaximumLength(30); RuleFor(x => x.WhatsApp).MaximumLength(30);
        RuleFor(x => x.Address).MaximumLength(500); RuleFor(x => x.Notes).MaximumLength(2000);
    }
}
public sealed class ProductValidator : AbstractValidator<ProductRequest>
{
    public ProductValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.Unit).NotEmpty().MaximumLength(20);
        RuleFor(x => x.UnitPrice).InclusiveBetween(0, 999999999m).PrecisionScale(18, 2, true);
    }
}
