using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>
/// Reflects quote events in the CRM. Only adds changes to the context: the caller saves them
/// together with the quote, so the concurrency check on the quote also guards these records.
/// </summary>
public sealed class QuoteActivity(IApplicationDbContext db)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task OnSent(Quote quote, CancellationToken ct)
    {
        var lead = await db.Leads
            .Where(x => x.CustomerId == quote.CustomerId && x.Stage != LeadStage.Won && x.Stage != LeadStage.Lost && x.QuoteId == null)
            .OrderByDescending(x => x.UpdatedAt)
            .FirstOrDefaultAsync(ct);
        if (lead == null)
        {
            lead = new Lead { BusinessId = quote.BusinessId, CustomerId = quote.CustomerId, Title = "Orçamento " + quote.Number, Source = "Orçamento" };
            db.Leads.Add(lead);
        }
        lead.QuoteId = quote.Id;
        lead.Stage = LeadStage.Proposal;
        lead.EstimatedValue = quote.Total;
        lead.UpdatedAt = DateTime.UtcNow;
        AddEvent(quote, $"Orçamento {quote.Number} enviado · {Money(quote.Total)}");
    }

    public async Task OnViewed(Quote quote, CancellationToken ct)
    {
        var customer = await CustomerName(quote, ct);
        AddEvent(quote, $"{customer} abriu o orçamento {quote.Number}");
        Notify(quote, AppNotificationType.QuoteViewed, "Orçamento visualizado", $"{customer} abriu o orçamento {quote.Number}.");
    }

    public async Task OnDecided(Quote quote, bool approved, CancellationToken ct)
    {
        var customer = await CustomerName(quote, ct);
        var verb = approved ? "aprovou" : "recusou";
        AddEvent(quote, $"{customer} {verb} o orçamento {quote.Number} · {Money(quote.Total)}");
        Notify(quote, approved ? AppNotificationType.QuoteApproved : AppNotificationType.QuoteRejected,
            approved ? "Orçamento aprovado" : "Orçamento recusado",
            $"{customer} {verb} o orçamento {quote.Number} de {Money(quote.Total)}.");
        var lead = await db.Leads.FirstOrDefaultAsync(x => x.QuoteId == quote.Id, ct);
        if (lead == null || !LeadRules.IsOpen(lead.Stage)) return; // Respect a decision the user already made.
        lead.Stage = approved ? LeadStage.Won : LeadStage.Lost;
        lead.LostReason = approved ? null : "Orçamento recusado pelo cliente";
        lead.UpdatedAt = DateTime.UtcNow;
    }

    public void OnRenewed(Quote quote) =>
        AddEvent(quote, $"Validade do orçamento {quote.Number} renovada até {quote.ExpirationDate:dd/MM/yyyy}");

    public async Task OnCancelled(Quote quote, CancellationToken ct)
    {
        AddEvent(quote, $"Orçamento {quote.Number} cancelado");
        // The negotiation goes on: the lead stays open and takes the next quote sent to this customer.
        var lead = await db.Leads.FirstOrDefaultAsync(x => x.QuoteId == quote.Id, ct);
        if (lead == null || !LeadRules.IsOpen(lead.Stage)) return;
        lead.QuoteId = null;
        lead.UpdatedAt = DateTime.UtcNow;
    }

    private void AddEvent(Quote quote, string text) => db.ConversationMessages.Add(new ConversationMessage
    {
        BusinessId = quote.BusinessId,
        CustomerId = quote.CustomerId,
        QuoteId = quote.Id,
        Direction = MessageDirection.Event,
        Channel = MessageChannel.System,
        Text = text
    });

    private void Notify(Quote quote, AppNotificationType type, string title, string message) => db.AppNotifications.Add(new AppNotification
    {
        BusinessId = quote.BusinessId,
        Type = type,
        Title = title,
        Message = message,
        Link = "/app/quotes/" + quote.Id
    });

    private Task<string> CustomerName(Quote quote, CancellationToken ct) =>
        db.Customers.AsNoTracking().Where(x => x.Id == quote.CustomerId).Select(x => x.Name).SingleAsync(ct);

    private static string Money(decimal value) => value.ToString("C", PtBr);
}
