namespace Orcai.Domain;

public sealed class BusinessRuleException(string message) : Exception(message);
public static class BusinessDate
{
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "America/Sao_Paulo"));
}
public static class QuoteRules
{
    public static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    public static void Calculate(Quote quote)
    {
        if (quote.Items.Count is < 1 or > 100) throw new BusinessRuleException("Inclua entre 1 e 100 itens.");
        foreach (var item in quote.Items)
        {
            if (item.Quantity <= 0 || item.Quantity > 1000000 || item.UnitPrice < 0 || item.UnitPrice > 999999999)
                throw new BusinessRuleException("Quantidade ou preço inválido.");
            var gross = Round(item.Quantity * item.UnitPrice);
            if (item.Discount < 0 || item.Discount > gross) throw new BusinessRuleException("Desconto do item excede seu valor.");
            item.Total = gross - item.Discount;
        }
        quote.Subtotal = quote.Items.Sum(x => Round(x.Quantity * x.UnitPrice));
        var net = quote.Items.Sum(x => x.Total);
        if (quote.Discount < 0 || quote.Discount > net) throw new BusinessRuleException("Desconto do orçamento excede o valor dos itens.");
        quote.Total = net - quote.Discount;
        if (quote.Total > 999999999999m || quote.Subtotal > 999999999999m) throw new BusinessRuleException("Valor do orçamento acima do limite.");
    }
    public static QuoteStatus Status(Quote quote, DateOnly today) =>
        quote.Status is QuoteStatus.Sent or QuoteStatus.Viewed && quote.ExpirationDate < today ? QuoteStatus.Expired : quote.Status;
    public static void Send(Quote quote, DateOnly today)
    {
        if (quote.Status is not (QuoteStatus.Draft or QuoteStatus.Sent or QuoteStatus.Viewed)) throw new BusinessRuleException("Este orçamento não pode ser enviado.");
        if (quote.ExpirationDate < today) throw new BusinessRuleException("Atualize a validade antes de enviar.");
        if (quote.Status == QuoteStatus.Draft) quote.Status = QuoteStatus.Sent;
        quote.UpdatedAt = DateTime.UtcNow;
    }
    public static void Decide(Quote quote, bool approve, DateOnly today)
    {
        if (Status(quote, today) is not (QuoteStatus.Sent or QuoteStatus.Viewed)) throw new BusinessRuleException("Este orçamento já foi respondido ou expirou.");
        quote.Status = approve ? QuoteStatus.Approved : QuoteStatus.Rejected;
        quote.RespondedAt = quote.UpdatedAt = DateTime.UtcNow;
    }
    public static Charge CreateCharge(Quote quote, DateOnly dueDate)
    {
        if (quote.Status != QuoteStatus.Approved) throw new BusinessRuleException("Somente orçamentos aprovados podem gerar cobrança.");
        if (quote.Total <= 0) throw new BusinessRuleException("Não é necessário cobrar um orçamento sem saldo.");
        return new Charge { BusinessId = quote.BusinessId, QuoteId = quote.Id, CustomerId = quote.CustomerId, Amount = quote.Total, DueDate = dueDate };
    }
    public static void MarkPaid(Charge charge, PaymentMethod method)
    {
        if (charge.Status is ChargeStatus.Paid or ChargeStatus.Cancelled) throw new BusinessRuleException("Esta cobrança já foi paga ou cancelada.");
        charge.Status = ChargeStatus.Paid; charge.PaymentMethod = method; charge.PaidAt = DateTime.UtcNow;
    }
}
