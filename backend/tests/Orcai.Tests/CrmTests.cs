using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;

namespace Orcai.Tests;

public sealed class CrmTests
{
    private static readonly DateTimeOffset Soon = DateTimeOffset.UtcNow.AddHours(2);

    private static async Task<Guid> Customer(HttpClient client, string name = "Cliente")
    {
        var response = await client.PostAsJsonAsync("/api/customers", new CustomerRequest(name, null, null, null, "11999998888", null, null));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Customer>())!.Id;
    }
    private static async Task<(Guid Id, string Token)> SentQuote(HttpClient client, Guid customerId)
    {
        var created = await client.PostAsJsonAsync("/api/quotes", new QuoteRequest(customerId, BusinessDate.Today.AddDays(30), 0, null, [new QuoteItemRequest(null, "Serviço", 1, 500, 0)]));
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var sent = await client.PostAsync($"/api/quotes/{id}/send", null);
        sent.EnsureSuccessStatusCode();
        return (id, (await sent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("publicToken").GetString()!);
    }
    private static async Task<JsonElement> Json(HttpClient client, string url) => await client.GetFromJsonAsync<JsonElement>(url);
    private static async Task<Guid> Lead(HttpClient client, Guid customerId, string title = "Reforma", LeadStage stage = LeadStage.New)
    {
        var response = await client.PostAsJsonAsync("/api/crm/leads", new LeadRequest(customerId, title, stage, 1000, null, null));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task ManualRecordsAreForEveryPlanButWhatsAppIsNot()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-extra");
        var customer = await Customer(client);
        var note = new ConversationMessageRequest(MessageDirection.Note, MessageChannel.Other, "Nota", null);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/conversations/{customer}/messages", note)).StatusCode);
        var thread = await Json(client, "/api/conversations/" + customer);
        Assert.Equal(1, thread.GetProperty("messages").GetArrayLength());
        Assert.False(thread.GetProperty("whatsApp").GetProperty("connected").GetBoolean());
        Assert.False(thread.GetProperty("whatsApp").GetProperty("agentEnabled").GetBoolean());
        Assert.False((await client.PostAsJsonAsync($"/api/whatsapp/{customer}/send", new WhatsAppSendRequest("Oi"))).IsSuccessStatusCode);
    }

    [Fact]
    public async Task OtherBusinessCannotReachCrmRecords()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-a");
        var customer = await Customer(client);
        var lead = await Lead(client, customer);
        var created = await client.PostAsJsonAsync("/api/agenda", new AppointmentRequest(customer, "Visita", AppointmentType.Visit, Soon, Soon.AddHours(1), null, null));
        var appointment = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var logged = await client.PostAsJsonAsync($"/api/conversations/{customer}/messages", new ConversationMessageRequest(MessageDirection.Note, MessageChannel.Other, "Interno", null));
        var message = (await logged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var (_, token) = await SentQuote(client, customer);
        await client.GetAsync("/api/public/quotes/" + token);
        var notification = (await Json(client, "/api/notifications")).GetProperty("items")[0].GetProperty("id").GetGuid();

        await CatalogTests.Register(client, "crm-b");

        Assert.Equal(0, (await Json(client, "/api/crm/leads")).GetArrayLength());
        Assert.Equal(0, (await Json(client, "/api/crm/summary")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await Json(client, "/api/crm/customers")).GetArrayLength());
        Assert.Equal(0, (await Json(client, "/api/crm/reactivation")).GetArrayLength());
        Assert.Equal(0, (await Json(client, "/api/agenda")).GetArrayLength());
        Assert.Equal(0, (await Json(client, "/api/conversations")).GetArrayLength());
        Assert.Equal(0, (await Json(client, "/api/notifications")).GetProperty("totalItems").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/crm/leads/" + lead, new LeadRequest(customer, "Hack", LeadStage.Won, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/crm/leads/{lead}/stage", new LeadStageRequest(LeadStage.Won, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/crm/leads/{lead}/task-history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/crm/leads/" + lead)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/agenda/{appointment}/status", new AppointmentStatusRequest(AppointmentStatus.Cancelled))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/agenda/" + appointment)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/conversations/" + customer)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/conversations/{customer}/messages", new ConversationMessageRequest(MessageDirection.Note, MessageChannel.Other, "x", null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/conversations/messages/" + message)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/notifications/" + notification, new NotificationReadRequest(true))).StatusCode);

        // References to another business are refused, not silently linked.
        var own = await Customer(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/crm/leads", new LeadRequest(customer, "Hack", LeadStage.New, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/agenda", new AppointmentRequest(customer, "Hack", AppointmentType.Visit, Soon, Soon.AddHours(1), null, null))).StatusCode);
        Assert.NotEqual(customer, own);
    }

    [Fact]
    public async Task AnonymousRequestsAreRejected()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        foreach (var url in new[] { "/api/crm/leads", "/api/agenda", "/api/conversations", "/api/notifications" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task QuoteEventsMoveTheLeadAndReachTheOwner()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-flow");
        var customer = await Customer(client, "Maria");
        var lead = await Lead(client, customer);

        var (quote, token) = await SentQuote(client, customer);
        var leads = await Json(client, "/api/crm/leads");
        Assert.Equal(1, leads.GetArrayLength()); // The open lead is reused instead of duplicated.
        Assert.Equal(lead, leads[0].GetProperty("id").GetGuid());
        Assert.Equal("Proposal", leads[0].GetProperty("stage").GetString());
        Assert.Equal(quote, leads[0].GetProperty("quoteId").GetGuid());
        Assert.Equal(500, leads[0].GetProperty("estimatedValue").GetDecimal());

        // Sending again must not repeat the event.
        (await client.PostAsync($"/api/quotes/{quote}/send", null)).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/public/quotes/" + token)).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/public/quotes/" + token)).EnsureSuccessStatusCode();
        var afterView = await Json(client, "/api/notifications");
        Assert.Equal(1, afterView.GetProperty("totalItems").GetInt32());
        Assert.Equal("QuoteViewed", afterView.GetProperty("items")[0].GetProperty("type").GetString());
        Assert.Equal(1, afterView.GetProperty("unread").GetInt32());
        Assert.True((await Json(client, "/api/crm/leads"))[0].GetProperty("score").GetInt32() >= 70); // Proposal + value + viewed.

        (await client.PostAsync($"/api/public/quotes/{token}/approve", null)).EnsureSuccessStatusCode();
        var won = (await Json(client, "/api/crm/leads"))[0];
        Assert.Equal("Won", won.GetProperty("stage").GetString());
        Assert.False(won.GetProperty("isHot").GetBoolean());
        var inbox = await Json(client, "/api/notifications");
        Assert.Equal("QuoteApproved", inbox.GetProperty("items")[0].GetProperty("type").GetString());
        Assert.Contains("Maria", inbox.GetProperty("items")[0].GetProperty("message").GetString());

        var thread = (await Json(client, "/api/conversations/" + customer)).GetProperty("messages");
        Assert.Equal(3, thread.GetArrayLength()); // Sent, viewed, approved.
        Assert.All(thread.EnumerateArray(), x => Assert.Equal("Event", x.GetProperty("direction").GetString()));

        var summary = await Json(client, "/api/crm/summary");
        Assert.Equal(100, summary.GetProperty("winRate").GetDecimal());
        Assert.Equal(500, summary.GetProperty("wonValue").GetDecimal());
    }

    [Fact]
    public async Task SentQuoteWithoutLeadCreatesOneAndRejectionLosesIt()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-auto");
        var customer = await Customer(client);
        var (_, token) = await SentQuote(client, customer);
        var created = (await Json(client, "/api/crm/leads"))[0];
        Assert.Equal("Proposal", created.GetProperty("stage").GetString());
        Assert.Equal("Orçamento", created.GetProperty("source").GetString());

        (await client.PostAsync($"/api/public/quotes/{token}/reject", null)).EnsureSuccessStatusCode();
        var lost = (await Json(client, "/api/crm/leads"))[0];
        Assert.Equal("Lost", lost.GetProperty("stage").GetString());
        Assert.False(string.IsNullOrEmpty(lost.GetProperty("lostReason").GetString()));
        Assert.Equal("QuoteRejected", (await Json(client, "/api/notifications")).GetProperty("items")[0].GetProperty("type").GetString());
    }

    [Fact]
    public async Task ManualDecisionIsNotOverwrittenByAQuoteResponse()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-manual");
        var customer = await Customer(client);
        var (_, token) = await SentQuote(client, customer);
        var lead = (await Json(client, "/api/crm/leads"))[0].GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync($"/api/crm/leads/{lead}/stage", new LeadStageRequest(LeadStage.Lost, "Desistiu"))).EnsureSuccessStatusCode();

        (await client.PostAsync($"/api/public/quotes/{token}/approve", null)).EnsureSuccessStatusCode();

        var current = (await Json(client, "/api/crm/leads"))[0];
        Assert.Equal("Lost", current.GetProperty("stage").GetString());
        Assert.Equal("Desistiu", current.GetProperty("lostReason").GetString());
    }

    [Fact]
    public async Task TaskChangesKeepHistoryAndValidate()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-task");
        var lead = await Lead(client, await Customer(client));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/crm/leads/{lead}/task", new LeadTaskRequest(" ", null, LeadTaskStatus.Open))).StatusCode);

        (await client.PostAsJsonAsync($"/api/crm/leads/{lead}/task", new LeadTaskRequest("Ligar", null, LeadTaskStatus.Open))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/crm/leads/{lead}/task", new LeadTaskRequest("Visitar", null, LeadTaskStatus.Open))).EnsureSuccessStatusCode();
        var done = await client.PostAsJsonAsync($"/api/crm/leads/{lead}/task", new LeadTaskRequest("Visitar", null, LeadTaskStatus.Completed));
        done.EnsureSuccessStatusCode();
        Assert.Equal("Completed", (await done.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("nextActionStatus").GetString());

        var history = (await Json(client, $"/api/crm/leads/{lead}/task-history")).EnumerateArray().ToArray();
        Assert.Equal(2, history.Length);
        Assert.Contains(history, x => x.GetProperty("description").GetString() == "Ligar" && x.GetProperty("outcome").GetString() == "Replaced");
        Assert.Contains(history, x => x.GetProperty("description").GetString() == "Visitar" && x.GetProperty("outcome").GetString() == "Completed");
    }

    [Fact]
    public async Task OverlappingAppointmentsConflictUntilCancelled()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-agenda");
        var first = await client.PostAsJsonAsync("/api/agenda", new AppointmentRequest(null, "Visita", AppointmentType.Visit, Soon, Soon.AddHours(1), null, null));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var id = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var overlap = new AppointmentRequest(null, "Outra", AppointmentType.Call, Soon.AddMinutes(30), Soon.AddHours(2), null, null);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/agenda", overlap)).StatusCode);
        // Touching ends do not overlap.
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/agenda", new AppointmentRequest(null, "Depois", AppointmentType.Call, Soon.AddHours(1), Soon.AddHours(2), null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/agenda", new AppointmentRequest(null, "Invertido", AppointmentType.Call, Soon, Soon.AddHours(-1), null, null))).StatusCode);

        // Editing an appointment does not conflict with itself.
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/agenda/" + id, new AppointmentRequest(null, "Visita 2", AppointmentType.Visit, Soon, Soon.AddHours(1), "Rua A", null))).StatusCode);

        (await client.PostAsJsonAsync($"/api/agenda/{id}/status", new AppointmentStatusRequest(AppointmentStatus.Cancelled))).EnsureSuccessStatusCode();
        var taken = new AppointmentRequest(null, "No lugar", AppointmentType.Call, Soon, Soon.AddHours(1), null, null);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/agenda", taken)).StatusCode);
        // Reopening the cancelled one would now double-book.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/agenda/{id}/status", new AppointmentStatusRequest(AppointmentStatus.Scheduled))).StatusCode);

        var range = await Json(client, $"/api/agenda?from={Uri.EscapeDataString(Soon.AddDays(5).ToString("O"))}");
        Assert.Equal(0, range.GetArrayLength());
    }

    [Fact]
    public async Task TimeBasedAlertsFireOnceAndAgainAfterReschedule()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-sweep");
        var created = await client.PostAsJsonAsync("/api/agenda", new AppointmentRequest(null, "Visita", AppointmentType.Visit, Soon, Soon.AddHours(1), null, null));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var lead = await Lead(client, await Customer(client));
        (await client.PostAsJsonAsync($"/api/crm/leads/{lead}/task", new LeadTaskRequest("Ligar", DateTimeOffset.UtcNow.AddMinutes(-5), LeadTaskStatus.Open))).EnsureSuccessStatusCode();

        Assert.Equal(2, (await Json(client, "/api/notifications/unread-count")).GetProperty("unread").GetInt32());
        Assert.Equal(2, (await Json(client, "/api/notifications/unread-count")).GetProperty("unread").GetInt32());
        Assert.True((await Json(client, "/api/crm/leads"))[0].GetProperty("isOverdue").GetBoolean());

        (await client.PostAsync("/api/notifications/read-all", null)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await Json(client, "/api/notifications/unread-count")).GetProperty("unread").GetInt32()); // Read alerts do not return.

        (await client.PutAsJsonAsync("/api/agenda/" + id, new AppointmentRequest(null, "Visita", AppointmentType.Visit, Soon.AddHours(3), Soon.AddHours(4), null, null))).EnsureSuccessStatusCode();
        Assert.Equal(1, (await Json(client, "/api/notifications/unread-count")).GetProperty("unread").GetInt32());

        var page = await Json(client, "/api/notifications?unreadOnly=true&page=1&pageSize=1");
        Assert.Equal(1, page.GetProperty("totalItems").GetInt32());
        var alert = page.GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/notifications/" + alert, new NotificationReadRequest(true))).StatusCode);
        Assert.Equal(0, (await Json(client, "/api/notifications/unread-count")).GetProperty("unread").GetInt32());
    }

    [Fact]
    public async Task OverdueChargeAndExpiringQuoteRaiseAlerts()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-overdue");
        var customer = await Customer(client);
        var (quote, token) = await SentQuote(client, customer);
        (await client.PostAsync($"/api/public/quotes/{token}/approve", null)).EnsureSuccessStatusCode();
        var charge = await client.PostAsJsonAsync("/api/charges", new ChargeRequest(quote, BusinessDate.Today.AddDays(1)));
        charge.EnsureSuccessStatusCode();
        var other = await Customer(client, "Outro");
        var (expiring, _) = await SentQuote(client, other);
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<OrcaiDbContext>();
            services.GetRequiredService<CurrentTenant>().BusinessId = await db.Businesses.IgnoreQueryFilters().Select(x => x.Id).SingleAsync();
            (await db.Charges.SingleAsync()).DueDate = BusinessDate.Today.AddDays(-1);
            (await db.Quotes.SingleAsync(x => x.Id == expiring)).ExpirationDate = BusinessDate.Today.AddDays(1);
            await db.SaveChangesAsync();
        }

        var items = (await Json(client, "/api/notifications")).GetProperty("items").EnumerateArray().Select(x => x.GetProperty("type").GetString()).ToArray();
        Assert.Contains("ChargeOverdue", items);
        Assert.Contains("QuoteExpiring", items);
    }

    [Fact]
    public async Task ConversationStateFollowsWhoSpokeLast()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-chat");
        var customer = await Customer(client, "João");
        var url = $"/api/conversations/{customer}/messages";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, new ConversationMessageRequest(MessageDirection.Outbound, MessageChannel.WhatsApp, " ", null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, new ConversationMessageRequest(MessageDirection.Event, MessageChannel.System, "Falso", null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, new ConversationMessageRequest(MessageDirection.Inbound, MessageChannel.Phone, "Futuro", DateTimeOffset.UtcNow.AddDays(1)))).StatusCode);

        (await client.PostAsJsonAsync(url, new ConversationMessageRequest(MessageDirection.Outbound, MessageChannel.WhatsApp, "Olá", DateTimeOffset.UtcNow.AddMinutes(-10)))).EnsureSuccessStatusCode();
        Assert.Equal(1, (await Json(client, "/api/conversations?filter=waiting")).GetArrayLength());
        Assert.Equal(0, (await Json(client, "/api/conversations?filter=reply")).GetArrayLength());

        (await client.PostAsJsonAsync(url, new ConversationMessageRequest(MessageDirection.Inbound, MessageChannel.WhatsApp, "Quanto custa?", DateTimeOffset.UtcNow.AddMinutes(-5)))).EnsureSuccessStatusCode();
        var note = await client.PostAsJsonAsync(url, new ConversationMessageRequest(MessageDirection.Note, MessageChannel.Other, "Cliente com pressa", DateTimeOffset.UtcNow.AddMinutes(-1)));
        note.EnsureSuccessStatusCode();
        var row = (await Json(client, "/api/conversations?filter=reply"))[0]; // A note does not answer the customer.
        Assert.Equal("Cliente com pressa", row.GetProperty("lastText").GetString());
        Assert.True(row.GetProperty("needsReply").GetBoolean());
        Assert.Equal(1, (await Json(client, "/api/conversations?search=jo")).GetArrayLength());
        Assert.Equal(0, (await Json(client, "/api/conversations?search=zzz")).GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/conversations?filter=x")).StatusCode);

        var thread = (await Json(client, "/api/conversations/" + customer)).GetProperty("messages");
        Assert.Equal("Olá", thread[0].GetProperty("text").GetString()); // Oldest first.

        var noteId = (await note.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/conversations/messages/" + noteId)).StatusCode);

        await SentQuote(client, customer);
        var eventId = (await Json(client, "/api/conversations/" + customer)).GetProperty("messages").EnumerateArray()
            .Single(x => x.GetProperty("direction").GetString() == "Event").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync("/api/conversations/messages/" + eventId)).StatusCode);
    }

    [Fact]
    public async Task ReactivationListsOnlyFollowUpsNotBeingHandled()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-reactivate");
        var silent = await Customer(client, "Silencioso");
        var (silentQuote, _) = await SentQuote(client, silent);
        var refused = await Customer(client, "Recusou");
        var (_, refusedToken) = await SentQuote(client, refused);
        (await client.PostAsync($"/api/public/quotes/{refusedToken}/reject", null)).EnsureSuccessStatusCode();
        var recent = await Customer(client, "Recente");
        await SentQuote(client, recent);
        var handled = await Customer(client, "Em andamento");
        var (handledQuote, _) = await SentQuote(client, handled);
        var regular = await Customer(client, "Antigo");
        var (regularQuote, regularToken) = await SentQuote(client, regular);
        (await client.PostAsync($"/api/public/quotes/{regularToken}/approve", null)).EnsureSuccessStatusCode();
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<OrcaiDbContext>();
            services.GetRequiredService<CurrentTenant>().BusinessId = await db.Businesses.IgnoreQueryFilters().Select(x => x.Id).SingleAsync();
            foreach (var id in new[] { silentQuote, handledQuote })
                (await db.Quotes.SingleAsync(x => x.Id == id)).UpdatedAt = DateTime.UtcNow.AddDays(-8);
            (await db.Quotes.SingleAsync(x => x.Id == regularQuote)).RespondedAt = DateTime.UtcNow.AddDays(-100);
            await db.SaveChangesAsync();
        }
        var handledLead = (await Json(client, "/api/crm/leads")).EnumerateArray().Single(x => x.GetProperty("customerId").GetGuid() == handled).GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync($"/api/crm/leads/{handledLead}/task", new LeadTaskRequest("Ligar", null, LeadTaskStatus.Open))).EnsureSuccessStatusCode();

        var rows = (await Json(client, "/api/crm/reactivation")).EnumerateArray().ToDictionary(x => x.GetProperty("customerName").GetString()!, x => x.GetProperty("category").GetString());
        Assert.Equal(3, rows.Count);
        Assert.Equal("no_response", rows["Silencioso"]);
        Assert.Equal("lost", rows["Recusou"]);
        Assert.Equal("return_due", rows["Antigo"]);
        Assert.Equal(1, (await Json(client, "/api/crm/reactivation?category=lost")).GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/crm/reactivation?category=x")).StatusCode);
    }

    [Fact]
    public async Task CustomerOverviewAndDeletionCoverCrmHistory()
    {
        using var factory = new ApiFactory(); using var client = factory.CreateReadyClient();
        await CatalogTests.Register(client, "crm-delete");
        var paying = await Customer(client, "Pagante");
        var (quote, token) = await SentQuote(client, paying);
        (await client.PostAsync($"/api/public/quotes/{token}/approve", null)).EnsureSuccessStatusCode();
        var charge = await client.PostAsJsonAsync("/api/charges", new ChargeRequest(quote, BusinessDate.Today));
        var chargeId = (await charge.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync($"/api/charges/{chargeId}/mark-paid", new PaymentRequest(PaymentMethod.Pix))).EnsureSuccessStatusCode();
        var row = (await Json(client, "/api/crm/customers?search=pag"))[0];
        Assert.Equal(1, row.GetProperty("quoteCount").GetInt32());
        Assert.Equal(500, row.GetProperty("approvedTotal").GetDecimal());
        Assert.Equal(500, row.GetProperty("receivedTotal").GetDecimal());
        Assert.Equal("Won", row.GetProperty("stage").GetString());

        var customer = await Customer(client, "Removível");
        var lead = await Lead(client, customer);
        (await client.PostAsJsonAsync($"/api/crm/leads/{lead}/task", new LeadTaskRequest("A", null, LeadTaskStatus.Open))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/crm/leads/{lead}/task", new LeadTaskRequest("B", null, LeadTaskStatus.Open))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/agenda", new AppointmentRequest(customer, "Visita", AppointmentType.Visit, Soon, Soon.AddHours(1), null, null))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/conversations/{customer}/messages", new ConversationMessageRequest(MessageDirection.Note, MessageChannel.Other, "Nota", null))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/customers/" + customer)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrcaiDbContext>();
        Assert.Empty(await db.Leads.IgnoreQueryFilters().Where(x => x.CustomerId == customer).ToListAsync());
        Assert.Empty(await db.LeadTaskHistory.IgnoreQueryFilters().Where(x => x.LeadId == lead).ToListAsync());
        Assert.Empty(await db.Appointments.IgnoreQueryFilters().Where(x => x.CustomerId == customer).ToListAsync());
        Assert.Empty(await db.ConversationMessages.IgnoreQueryFilters().Where(x => x.CustomerId == customer).ToListAsync());
    }

    [Theory]
    [InlineData(LeadStage.New, false, false, false, 10)]
    [InlineData(LeadStage.Qualified, true, true, false, 60)]
    [InlineData(LeadStage.Proposal, true, true, true, 95)]
    [InlineData(LeadStage.Won, true, true, true, 0)]
    [InlineData(LeadStage.Lost, true, true, true, 0)]
    public void ScoreWeighsStageValueActionAndEngagement(LeadStage stage, bool value, bool action, bool engaged, int expected) =>
        Assert.Equal(expected, LeadRules.Score(stage, value, action, engaged));
}
