using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class WhatsAppService(IApplicationDbContext db, ICurrentTenant tenant, IWhatsAppClient whatsApp, ITokenProtector protector, INotificationContext notifications, IValidator<WhatsAppConnectionRequest> validator, IConfigProvider config) : ServiceBase(notifications), IWhatsAppService
{
    private const int MaxText = 4000;
    private static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public Task<ServiceResult> SaveConnection(WhatsAppConnectionRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(validator, r, ct)) return Invalid();
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            if (!(await config.CurrentPlan(ct)).IncludesAgent) return Reject("A integração com o WhatsApp não faz parte do seu plano.", NotificationKind.Conflict);
            if (!protector.IsConfigured) return Reject("A integração com o WhatsApp ainda não foi habilitada neste ambiente.", NotificationKind.Conflict);
            var connection = await db.WhatsAppConnections.SingleOrDefaultAsync(ct);
            var phoneChanged = connection?.PhoneNumberId != r.PhoneNumberId;
            var token = string.IsNullOrWhiteSpace(r.AccessToken) ? null : r.AccessToken.Trim();
            if (token == null && (connection == null || phoneChanged)) return Reject("Informe o token de acesso.", key: nameof(r.AccessToken));
            // A number is claimed only with a token that can operate it, so nobody can capture another business's messages.
            string? display = connection?.DisplayPhone;
            if (token != null)
            {
                try { display = await whatsApp.Verify(r.PhoneNumberId, token, ct); }
                catch (WhatsAppSendException) { return Reject("A Meta não confirmou este número e token.", key: nameof(r.AccessToken)); }
                if (await db.WhatsAppConnections.IgnoreQueryFilters().AnyAsync(x => x.PhoneNumberId == r.PhoneNumberId && x.BusinessId != businessId, ct))
                    return Reject("Este número já está conectado a outra empresa.", NotificationKind.Conflict);
            }
            if (connection == null)
            {
                connection = new WhatsAppConnection { BusinessId = businessId };
                db.WhatsAppConnections.Add(connection);
            }
            connection.PhoneNumberId = r.PhoneNumberId;
            connection.DisplayPhone = display;
            if (token != null) connection.EncryptedToken = protector.Protect(token);
            connection.AgentEnabled = r.AgentEnabled;
            connection.AgentInstructions = string.IsNullOrWhiteSpace(r.AgentInstructions) ? null : r.AgentInstructions.Trim();
            connection.UpdatedAt = DateTime.UtcNow;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { return Reject("Este número já está conectado a outra empresa.", NotificationKind.Conflict); }
            return Ok(new { connection.PhoneNumberId, connection.DisplayPhone, connection.AgentEnabled, connection.AgentInstructions });
        });

    public Task<ServiceResult> DeleteConnection(CancellationToken ct) => Execute(async () =>
        {
            var connection = await db.WhatsAppConnections.SingleOrDefaultAsync(ct);
            if (connection == null) return NotFound();
            db.WhatsAppConnections.Remove(connection);
            await db.SaveChangesAsync(ct);
            return NoContent();
        });

    public Task<ServiceResult> Send(Guid customerId, WhatsAppSendRequest r, CancellationToken ct) => Execute(async () =>
        {
            var text = r.Text?.Trim();
            if (string.IsNullOrEmpty(text) || text.Length > MaxText) return Reject("Escreva uma mensagem de até 4.000 caracteres.", key: nameof(r.Text));
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            if (!await db.Customers.AnyAsync(x => x.Id == customerId, ct)) return NotFound();
            var plan = await config.CurrentPlan(ct);
            var connection = await db.WhatsAppConnections.AsNoTracking().SingleOrDefaultAsync(ct);
            if (!plan.IncludesAgent || connection == null) return Reject("Conecte o WhatsApp em um plano com agente para enviar por aqui.", NotificationKind.Conflict);
            var state = await db.ConversationStates.SingleOrDefaultAsync(x => x.CustomerId == customerId, ct);
            var now = DateTime.UtcNow;
            if (state?.WaId == null || state.LastInboundAt == null || state.LastInboundAt < now - Window)
                return Reject("Fora da janela de 24 horas da Meta: abra o WhatsApp para falar com este cliente.", NotificationKind.Conflict);
            if (await PlanUsage.WhatsAppMessages(db, ct) >= plan.MonthlyWhatsAppMessages)
                return Reject("O limite de mensagens gratuitas deste mês foi atingido: abra o WhatsApp para falar com este cliente.", NotificationKind.Conflict);
            string? externalId;
            try { externalId = await whatsApp.SendText(connection.PhoneNumberId, protector.Unprotect(connection.EncryptedToken), state.WaId, text, ct); }
            catch (WhatsAppSendException ex) { return Reject(ex.Message, NotificationKind.Conflict); }
            db.ConversationMessages.Add(new ConversationMessage { BusinessId = businessId, CustomerId = customerId, Direction = MessageDirection.Outbound, Channel = MessageChannel.WhatsApp, Text = text, ExternalId = externalId });
            // Whoever answers takes over: the agent must not talk over a person.
            state.AgentPaused = true;
            state.PauseReason = "Você assumiu o atendimento";
            await CancelPending(customerId, ct);
            await db.SaveChangesAsync(ct);
            return Created("/api/conversations/" + customerId, new { Sent = true });
        });

    public Task<ServiceResult> SetAgentPaused(Guid customerId, bool paused, CancellationToken ct) => Execute(async () =>
        {
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            if (!await db.Customers.AnyAsync(x => x.Id == customerId, ct)) return NotFound();
            var state = await db.ConversationStates.SingleOrDefaultAsync(x => x.CustomerId == customerId, ct);
            if (state == null)
            {
                state = new ConversationState { BusinessId = businessId, CustomerId = customerId };
                db.ConversationStates.Add(state);
            }
            state.AgentPaused = paused;
            state.PauseReason = paused ? "Você assumiu o atendimento" : null;
            if (paused) await CancelPending(customerId, ct);
            await db.SaveChangesAsync(ct);
            return Ok(new { state.AgentPaused });
        });

    private async Task CancelPending(Guid customerId, CancellationToken ct)
    {
        foreach (var message in await db.ConversationMessages.Where(x => x.CustomerId == customerId && x.AgentStatus == AgentMessageStatus.Pending).ToListAsync(ct))
            message.AgentStatus = AgentMessageStatus.None;
    }

    /// <summary>Stores what Meta delivered and returns fast; the agent answers from the background worker.</summary>
    public async Task AcceptWebhook(JsonElement root, CancellationToken ct)
    {
        if (!root.TryGetProperty("entry", out var entries) || entries.ValueKind != JsonValueKind.Array) return;
        foreach (var entry in entries.EnumerateArray())
        {
            if (!entry.TryGetProperty("changes", out var changes) || changes.ValueKind != JsonValueKind.Array) continue;
            foreach (var change in changes.EnumerateArray())
            {
                if (!change.TryGetProperty("value", out var value) || !value.TryGetProperty("metadata", out var metadata)) continue;
                if (!value.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array) continue;
                var phoneNumberId = String(metadata, "phone_number_id");
                if (phoneNumberId == null) continue;
                // Only this lookup bypasses tenant filters. The tenant comes from the verified number, never from the caller.
                var businessId = await db.WhatsAppConnections.IgnoreQueryFilters().AsNoTracking()
                    .Where(x => x.PhoneNumberId == phoneNumberId).Select(x => (Guid?)x.BusinessId).SingleOrDefaultAsync(ct);
                if (businessId == null) continue;
                db.ClearTracking();
                tenant.BusinessId = businessId;
                foreach (var message in messages.EnumerateArray()) await Receive(businessId.Value, value, message, ct);
            }
        }
    }

    private async Task Receive(Guid businessId, JsonElement value, JsonElement message, CancellationToken ct)
    {
        var id = String(message, "id");
        var from = PhoneNumbers.Digits(String(message, "from"));
        var text = Text(message);
        if (string.IsNullOrWhiteSpace(id) || id.Length > 256 || from.Length is < 8 or > 15 || text == null) return;
        if (await db.ConversationMessages.AnyAsync(x => x.ExternalId == id, ct)) return; // Meta redelivers webhooks.

        var customer = await FindOrCreateCustomer(businessId, from, value, ct);
        var plan = await config.CurrentPlan(ct);
        var connection = await db.WhatsAppConnections.AsNoTracking().SingleAsync(ct);
        var state = await db.ConversationStates.SingleOrDefaultAsync(x => x.CustomerId == customer.Id, ct);
        if (state == null)
        {
            state = new ConversationState { BusinessId = businessId, CustomerId = customer.Id };
            db.ConversationStates.Add(state);
        }
        state.WaId = from;
        state.LastInboundAt = DateTime.UtcNow;
        var agentAnswers = plan.IncludesAgent && connection.AgentEnabled && !state.AgentPaused;
        db.ConversationMessages.Add(new ConversationMessage
        {
            BusinessId = businessId,
            CustomerId = customer.Id,
            Direction = MessageDirection.Inbound,
            Channel = MessageChannel.WhatsApp,
            Text = text.Length > MaxText ? text[..MaxText] : text,
            ExternalId = id,
            AgentStatus = agentAnswers ? AgentMessageStatus.Pending : AgentMessageStatus.None
        });
        if (!await db.Leads.AnyAsync(x => x.CustomerId == customer.Id && x.Stage != LeadStage.Won && x.Stage != LeadStage.Lost, ct))
            db.Leads.Add(new Lead { BusinessId = businessId, CustomerId = customer.Id, Title = "Contato pelo WhatsApp", Source = "WhatsApp" });
        if (!agentAnswers) await NotifyOwner(businessId, customer, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ClearTracking(); } // Parallel redelivery of the same message: the unique index kept one copy.
    }

    private async Task<Customer> FindOrCreateCustomer(Guid businessId, string from, JsonElement value, CancellationToken ct)
    {
        var known = await db.Customers.Where(x => x.WhatsApp != null || x.Phone != null).ToListAsync(ct);
        var customer = known.FirstOrDefault(x => PhoneNumbers.Same(x.WhatsApp, from)) ?? known.FirstOrDefault(x => PhoneNumbers.Same(x.Phone, from));
        if (customer != null) return customer;
        customer = new Customer { BusinessId = businessId, Name = ProfileName(value) ?? "+" + from, WhatsApp = from };
        db.Customers.Add(customer);
        return customer;
    }

    /// <summary>One alert per customer per hour, so a chatty conversation does not flood the inbox.</summary>
    private async Task NotifyOwner(Guid businessId, Customer customer, CancellationToken ct)
    {
        var key = $"whatsapp:{customer.Id}:{DateTime.UtcNow:yyyyMMddHH}";
        if (await db.AppNotifications.AnyAsync(x => x.DedupKey == key, ct)) return;
        db.AppNotifications.Add(new AppNotification
        {
            BusinessId = businessId,
            Type = AppNotificationType.WhatsAppMessage,
            Title = "Nova mensagem no WhatsApp",
            Message = $"{customer.Name} enviou uma mensagem e aguarda sua resposta.",
            Link = "/app/conversations?customer=" + customer.Id,
            DedupKey = key
        });
    }

    private static string? ProfileName(JsonElement value)
    {
        if (!value.TryGetProperty("contacts", out var contacts) || contacts.ValueKind != JsonValueKind.Array || contacts.GetArrayLength() == 0) return null;
        if (!contacts[0].TryGetProperty("profile", out var profile)) return null;
        var name = String(profile, "name")?.Trim();
        return string.IsNullOrEmpty(name) ? null : name.Length > 160 ? name[..160] : name;
    }

    private static string? Text(JsonElement message)
    {
        var type = String(message, "type");
        if (type == "text" && message.TryGetProperty("text", out var text)) return String(text, "body");
        return type switch
        {
            "image" => "[Imagem]",
            "audio" => "[Áudio]",
            "video" => "[Vídeo]",
            "document" => "[Documento]",
            "sticker" => "[Figurinha]",
            "location" => "[Localização]",
            "contacts" => "[Contato]",
            _ => null
        };
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
