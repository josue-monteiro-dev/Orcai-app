using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>Finds conversations with settled customer messages and claims each for a single turn.</summary>
public sealed class AgentInbox(OrcaiDbContext db, IServiceScopeFactory scopes, IConfigProvider config) : IAgentInbox
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    public async Task<int> ProcessDue(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var platform = await config.Platform(ct);
        var quiet = TimeSpan.FromSeconds(platform.AgentQuietSeconds);
        var burst = TimeSpan.FromSeconds(platform.AgentBurstWaitSeconds);
        var pending = await db.ConversationMessages.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.AgentStatus == AgentMessageStatus.Pending && (x.AgentRetryAt == null || x.AgentRetryAt <= now))
            .OrderBy(x => x.CreatedAt).Take(100)
            .Select(x => new { x.BusinessId, x.CustomerId, x.CreatedAt }).ToListAsync(ct);
        var ready = pending.GroupBy(x => (x.BusinessId, x.CustomerId))
            // Several short messages in a row get one answer, after the customer pauses.
            .Where(g => g.Max(x => x.CreatedAt) <= now - quiet || g.Min(x => x.CreatedAt) <= now - burst)
            .Select(g => g.Key).ToArray();
        var claimed = new List<(Guid BusinessId, Guid CustomerId)>();
        foreach (var key in ready)
        {
            var count = await db.ConversationStates.IgnoreQueryFilters()
                .Where(x => x.BusinessId == key.BusinessId && x.CustomerId == key.CustomerId && (x.LeaseUntil == null || x.LeaseUntil <= now))
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.LeaseUntil, now + Lease), ct);
            if (count > 0) claimed.Add(key);
        }
        await Parallel.ForEachAsync(claimed, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (key, token) =>
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<AgentTurn>().Run(key.BusinessId, key.CustomerId, token);
        });
        return claimed.Count;
    }
}

/// <summary>One answer of the agent to one customer. Runs in its own scope, with the tenant of the conversation.</summary>
public sealed class AgentTurn(OrcaiDbContext db, CurrentTenant tenant, IAiClient ai, IWhatsAppClient whatsApp, ITokenProtector protector, IIntegrationSettings settings, IQuoteService quotes, IConfigProvider config)
{
    private const int MaxReply = 4000; // Meta's text limit is 4096.
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly AiTool[] Tools =
    [
        new("create_quote", "Cria e envia ao cliente um orçamento com itens do catálogo. Use quando o cliente pedir preço ou orçamento e souber os itens e quantidades.", new
        {
            type = "object",
            properties = new
            {
                items = new
                {
                    type = "array",
                    items = new
                    {
                        type = "object",
                        properties = new
                        {
                            product = new { type = "integer", description = "Número do item no catálogo." },
                            quantity = new { type = "number", description = "Quantidade, maior que zero." }
                        },
                        required = new[] { "product", "quantity" },
                        additionalProperties = false
                    }
                }
            },
            required = new[] { "items" },
            additionalProperties = false
        }),
        new("handoff_to_human", "Passa a conversa para uma pessoa da empresa. Use para item fora do catálogo, desconto, negociação, reclamação, ou se o cliente pedir.", new
        {
            type = "object",
            properties = new { reason = new { type = "string", description = "Motivo em poucas palavras." } },
            required = new[] { "reason" },
            additionalProperties = false
        })
    ];

    public async Task Run(Guid businessId, Guid customerId, CancellationToken ct)
    {
        tenant.BusinessId = businessId;
        var messages = await db.ConversationMessages.Where(x => x.CustomerId == customerId && x.AgentStatus == AgentMessageStatus.Pending)
            .OrderBy(x => x.OccurredAt).ThenBy(x => x.CreatedAt).ToListAsync(ct);
        var state = await db.ConversationStates.SingleAsync(x => x.CustomerId == customerId, ct);
        try
        {
            if (messages.Count > 0) await Answer(businessId, customerId, messages, state, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await Fail(businessId, customerId, state, ct);
        }
        finally
        {
            await db.ConversationStates.Where(x => x.Id == state.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.LeaseUntil, (DateTime?)null), CancellationToken.None);
        }
    }

    private async Task Answer(Guid businessId, Guid customerId, List<ConversationMessage> messages, ConversationState state, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
        var plan = await config.CurrentPlan(ct);
        var connection = await db.WhatsAppConnections.AsNoTracking().SingleOrDefaultAsync(ct);
        // A reply composed in an earlier attempt is resent as is, so a failed send never creates a second quote.
        // It comes first because a handoff has already paused the agent and still owes the customer its message.
        var prepared = messages.Select(x => x.PreparedReply).FirstOrDefault(x => x != null);
        if (connection == null || !plan.IncludesAgent || !BillingRules.HasAccess(business, DateTime.UtcNow) || (prepared == null && (!connection.AgentEnabled || state.AgentPaused)))
        {
            Finish(messages);
            await db.SaveChangesAsync(ct);
            return;
        }
        // Above the cap nothing goes out, not even the handoff text: the free tier is a hard limit.
        if (await PlanUsage.WhatsAppMessages(db, ct) >= plan.MonthlyWhatsAppMessages)
        {
            await AlertLimitReached(businessId, customerId, ct);
            Finish(messages);
            await db.SaveChangesAsync(ct);
            return;
        }
        var reply = prepared ?? await Decide(businessId, customerId, business, plan, connection, messages, state, ct);
        var externalId = await whatsApp.SendText(connection.PhoneNumberId, protector.Unprotect(connection.EncryptedToken), state.WaId!, reply, ct);
        db.ConversationMessages.Add(new ConversationMessage { BusinessId = businessId, CustomerId = customerId, Direction = MessageDirection.Outbound, Channel = MessageChannel.WhatsApp, Text = reply, ExternalId = externalId, IsAgent = true });
        Finish(messages);
        await db.SaveChangesAsync(ct);
    }

    private async Task<string> Decide(Guid businessId, Guid customerId, Business business, Plan plan, WhatsAppConnection connection, List<ConversationMessage> messages, ConversationState state, CancellationToken ct)
    {
        var used = await PlanUsage.AgentConversations(db, ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (!used.Contains((customerId, today)) && used.Count >= plan.MonthlyAgentConversations)
            return await Handoff(businessId, customerId, business, messages, state, "Limite de conversas do plano atingido", ct);
        var model = await config.Model(plan, AiFeature.Agent, ct);
        if (!ai.IsConfigured || model == null)
            return await Handoff(businessId, customerId, business, messages, state, "IA indisponível", ct);

        var platform = await config.Platform(ct);
        var preferences = await config.Business(ct);
        var catalog = await db.Products.AsNoTracking().Where(x => x.Active).OrderBy(x => x.Name).Take(platform.AgentCatalogSize).ToListAsync(ct);
        var knowledge = await db.KnowledgeEntries.AsNoTracking().OrderBy(x => x.Title).Take(platform.AgentKnowledgeEntries).ToListAsync(ct);
        var history = await db.ConversationMessages.AsNoTracking()
            .Where(x => x.CustomerId == customerId && (x.Direction == MessageDirection.Inbound || x.Direction == MessageDirection.Outbound))
            .OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.CreatedAt).Take(platform.AgentHistorySize).ToListAsync(ct);
        history.Reverse();
        var response = await ai.Complete(new AiRequest(model.Model, Instructions(platform, preferences, business, connection, knowledge, catalog),
            history.Select(x => new AiMessage(x.Direction == MessageDirection.Inbound ? "user" : "assistant", x.Text)).ToArray(), Tools), ct);
        // Saved first: the provider charged for this call even if what follows fails.
        PlanUsage.Record(db, businessId, AiFeature.Agent, response.Usage, model, customerId);
        await db.SaveChangesAsync(ct);

        if (response.ToolCall is { Name: "create_quote" } call)
            return await CreateQuote(businessId, customerId, business, catalog, call.Arguments, messages, state, ct);
        if (response.ToolCall is { Name: "handoff_to_human" } handoff)
            return await Handoff(businessId, customerId, business, messages, state, Reason(handoff.Arguments), ct);

        var text = response.Text?.Trim();
        // A price stated in chat could contradict the catalog. Quotes carry the prices; free text must not invent them.
        if (string.IsNullOrEmpty(text) || !AiGuards.OnlyKnownAmounts(text, catalog.Select(x => x.UnitPrice)))
            return await Handoff(businessId, customerId, business, messages, state, "Resposta da IA retida por citar valor fora do catálogo", ct);
        return await Prepare(messages, text.Length > MaxReply ? text[..MaxReply] : text, ct);
    }

    /// <summary>The prompt comes from the platform table; the catalog and the owner's data are always appended, whatever it says.</summary>
    private static string Instructions(PlatformSettings platform, BusinessSettings preferences, Business business, WhatsAppConnection connection, List<KnowledgeEntry> knowledge, List<ProductService> catalog)
    {
        var prompt = platform.AgentPrompt.Replace("{empresa}", business.Name).Replace("{agente}", preferences.AgentName).Replace("{tom}", preferences.AgentTone);
        var lines = catalog.Select((x, i) => $"{i + 1}. {x.Name} — R$ {x.UnitPrice.ToString("N2", PtBr)} por {x.Unit}" + (string.IsNullOrWhiteSpace(x.Description) ? "" : $" ({x.Description})"));
        var facts = knowledge.Select(x => $"- {x.Title}: {x.Content}").ToList();
        if (!string.IsNullOrWhiteSpace(connection.AgentInstructions)) facts.Insert(0, connection.AgentInstructions);
        return $"""
            {prompt}

            Sobre a empresa, segundo o proprietário:
            {(facts.Count > 0 ? string.Join("\n", facts) : "Sem informações adicionais.")}

            Catálogo:
            {(lines.Any() ? string.Join("\n", lines) : "Vazio: encaminhe pedidos de orçamento para uma pessoa.")}
            """;
    }

    private async Task<string> CreateQuote(Guid businessId, Guid customerId, Business business, List<ProductService> catalog, string arguments, List<ConversationMessage> messages, ConversationState state, CancellationToken ct)
    {
        var items = ParseItems(arguments, catalog);
        if (items == null) return await Handoff(businessId, customerId, business, messages, state, "A IA não conseguiu montar o orçamento", ct);
        var since = DateTime.UtcNow.AddDays(-1);
        if (await db.Quotes.CountAsync(x => x.CustomerId == customerId && x.CreatedAt >= since, ct) >= (await config.Platform(ct)).AgentMaxQuotesPerDay)
            return await Handoff(businessId, customerId, business, messages, state, "Muitos orçamentos para o mesmo cliente em 24 horas", ct);

        // The quote and the prepared reply commit together: a retry resends the reply instead of quoting again.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var created = await quotes.CreateQuote(new QuoteRequest(customerId, BusinessDate.Today.AddDays((await config.Business(ct)).DefaultQuoteValidityDays), 0, null, items), ct);
        if (created.Outcome != ServiceOutcome.Created)
        {
            await transaction.RollbackAsync(ct);
            db.ClearTracking();
            return await HandoffAfterClear(businessId, customerId, business, messages, state, "O orçamento gerado pela IA foi recusado", ct);
        }
        var quoteId = Guid.Parse(created.Location!.Split('/').Last());
        var sent = await quotes.Send(quoteId, ct);
        if (sent.Outcome != ServiceOutcome.Ok) throw new InvalidOperationException("O orçamento criado pelo agente não pôde ser enviado.");
        var quote = await db.Quotes.AsNoTracking().Include(x => x.Items).SingleAsync(x => x.Id == quoteId, ct);
        var reply = await Prepare(messages, QuoteText(quote), ct);
        await transaction.CommitAsync(ct);
        return reply;
    }

    private async Task<string> HandoffAfterClear(Guid businessId, Guid customerId, Business business, List<ConversationMessage> messages, ConversationState state, string reason, CancellationToken ct)
    {
        foreach (var message in messages) db.ConversationMessages.Attach(message);
        db.ConversationStates.Attach(state);
        return await Handoff(businessId, customerId, business, messages, state, reason, ct);
    }

    private static List<QuoteItemRequest>? ParseItems(string arguments, List<ProductService> catalog)
    {
        try
        {
            using var document = JsonDocument.Parse(arguments);
            var result = new List<QuoteItemRequest>();
            foreach (var item in document.RootElement.GetProperty("items").EnumerateArray())
            {
                var index = item.GetProperty("product").GetInt32();
                var quantity = item.GetProperty("quantity").GetDecimal();
                if (index < 1 || index > catalog.Count || quantity <= 0) return null;
                var product = catalog[index - 1];
                // The price always comes from the catalog: the model chooses items, never amounts.
                result.Add(new QuoteItemRequest(product.Id, product.Name, quantity, product.UnitPrice, 0));
            }
            return result.Count is > 0 and <= 20 ? result : null;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private string QuoteText(Quote quote)
    {
        var items = quote.Items.OrderBy(x => x.Position).Select(x => $"• {x.Description} ({x.Quantity:0.####}): {x.Total.ToString("C", PtBr)}");
        return $"Preparei seu orçamento {quote.Number}:\n\n{string.Join("\n", items)}\n\n*Total: {quote.Total.ToString("C", PtBr)}*\nVálido até {quote.ExpirationDate:dd/MM/yyyy}.\n\nPara ver os detalhes e aprovar:\n{settings.PublicBaseUrl}/q/{quote.PublicToken}";
    }

    private async Task<string> Handoff(Guid businessId, Guid customerId, Business business, List<ConversationMessage> messages, ConversationState state, string reason, CancellationToken ct)
    {
        state.AgentPaused = true;
        state.PauseReason = reason.Length > 240 ? reason[..240] : reason;
        AddHandoffAlert(businessId, customerId, reason);
        return await Prepare(messages, (await config.Platform(ct)).HandoffMessage.Replace("{empresa}", business.Name), ct);
    }

    private async Task AlertLimitReached(Guid businessId, Guid customerId, CancellationToken ct)
    {
        var key = $"whatsapp-limit:{BusinessDate.Today:yyyyMM}";
        if (await db.AppNotifications.AnyAsync(x => x.DedupKey == key, ct)) return;
        db.AppNotifications.Add(new AppNotification
        {
            BusinessId = businessId,
            Type = AppNotificationType.AgentHandoff,
            Title = "Limite de mensagens atingido",
            Message = "O agente parou de responder até o próximo mês, para não gerar cobrança da Meta. Responda os clientes pelo seu WhatsApp.",
            Link = "/app/conversations?customer=" + customerId,
            DedupKey = key
        });
    }

    private void AddHandoffAlert(Guid businessId, Guid customerId, string reason) => db.AppNotifications.Add(new AppNotification
    {
        BusinessId = businessId,
        Type = AppNotificationType.AgentHandoff,
        Title = "O agente pediu sua ajuda",
        Message = reason.Length > 400 ? reason[..400] : reason,
        Link = "/app/conversations?customer=" + customerId
    });

    private async Task<string> Prepare(List<ConversationMessage> messages, string reply, CancellationToken ct)
    {
        // Quote numbering may clear the tracker when it retries.
        foreach (var message in messages)
            if (db.Entry(message).State == EntityState.Detached) db.ConversationMessages.Attach(message);
        messages[0].PreparedReply = reply;
        await db.SaveChangesAsync(ct);
        return reply;
    }

    private static void Finish(List<ConversationMessage> messages)
    {
        foreach (var message in messages)
        {
            message.AgentStatus = AgentMessageStatus.Done;
            message.PreparedReply = null;
        }
    }

    /// <summary>Retries with backoff; after the last attempt the owner is told, so the customer is never left silently unanswered.</summary>
    private async Task Fail(Guid businessId, Guid customerId, ConversationState state, CancellationToken ct)
    {
        db.ClearTracking();
        var messages = await db.ConversationMessages.Where(x => x.CustomerId == customerId && x.AgentStatus == AgentMessageStatus.Pending).ToListAsync(ct);
        if (messages.Count == 0) return;
        var attempts = messages.Max(x => x.AgentAttempts) + 1;
        var maxAttempts = (await config.Platform(ct)).AgentMaxAttempts;
        foreach (var message in messages)
        {
            message.AgentAttempts = attempts;
            message.AgentRetryAt = DateTime.UtcNow.AddMinutes(Math.Pow(2, attempts));
            if (attempts >= maxAttempts) message.AgentStatus = AgentMessageStatus.Failed;
        }
        if (attempts >= maxAttempts)
        {
            var current = await db.ConversationStates.SingleAsync(x => x.Id == state.Id, ct);
            current.AgentPaused = true;
            current.PauseReason = "O agente não conseguiu responder";
            AddHandoffAlert(businessId, customerId, "O agente não conseguiu responder este cliente. Responda por aqui.");
        }
        await db.SaveChangesAsync(ct);
    }

    private static string Reason(string arguments)
    {
        try
        {
            using var document = JsonDocument.Parse(arguments);
            return document.RootElement.GetProperty("reason").GetString() ?? "Pedido de atendimento humano";
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return "Pedido de atendimento humano";
        }
    }
}
