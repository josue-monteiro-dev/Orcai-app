using FluentValidation;
namespace Orcai.Application;

/// <summary>
/// Data Asaas asks to open the business's subaccount. Person (CPF) needs a birth date; company (CNPJ) needs its type
/// (MEI, LIMITED, INDIVIDUAL or ASSOCIATION). IncomeValue is the monthly income or revenue.
/// </summary>
public record PaymentAccountRequest(string Name, string Email, string CpfCnpj, string? BirthDate, string? CompanyType, string MobilePhone,
    string Address, string AddressNumber, string? Complement, string Province, string PostalCode, decimal IncomeValue);

public sealed class PaymentAccountValidator : AbstractValidator<PaymentAccountRequest>
{
    public static string Digits(string? value) => new((value ?? "").Where(char.IsDigit).ToArray());

    public PaymentAccountValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.CpfCnpj).Must(x => Digits(x).Length is 11 or 14).WithMessage("Informe um CPF ou CNPJ válido.");
        RuleFor(x => x.BirthDate).Must(x => DateOnly.TryParseExact(x, "yyyy-MM-dd", out _)).When(x => Digits(x.CpfCnpj).Length == 11)
            .WithMessage("Informe a data de nascimento.");
        RuleFor(x => x.CompanyType).Must(x => x is "MEI" or "LIMITED" or "INDIVIDUAL" or "ASSOCIATION").When(x => Digits(x.CpfCnpj).Length == 14)
            .WithMessage("Escolha o tipo de empresa.");
        RuleFor(x => x.MobilePhone).Must(x => Digits(x).Length is 10 or 11).WithMessage("Informe o celular com DDD.");
        RuleFor(x => x.Address).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AddressNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Complement).MaximumLength(100);
        RuleFor(x => x.Province).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PostalCode).Must(x => Digits(x).Length == 8).WithMessage("Informe o CEP.");
        RuleFor(x => x.IncomeValue).GreaterThan(0).LessThan(100_000_000).WithMessage("Informe a renda ou o faturamento mensal.");
    }
}

public record AsaasSubaccount(string Id, string WalletId, string ApiKey);
/// <summary>General is APPROVED, PENDING, AWAITING_APPROVAL or REJECTED. Links lead to the pending document uploads.</summary>
public record AsaasSubaccountStatus(string General, IReadOnlyList<string> DocumentLinks);
public record QuoteCheckoutRequest(Guid ChargeId, string QuoteNumber, string BusinessName, decimal Amount, string WalletId, decimal BusinessSharePercent, string ReturnUrl);

public interface IPaymentAccountService
{
    /// <summary>Whether online payment is offered, and the business's subaccount with its approval status.</summary>
    Task<ServiceResult> Get(CancellationToken ct);
    Task<ServiceResult> Create(PaymentAccountRequest r, CancellationToken ct);
}
