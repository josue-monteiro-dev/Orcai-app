import { quotePreview } from "../src/format";
import { test, expect, type Page } from "@playwright/test";

// The workspace bell polls this; a real 401 for the fixture token would end the session.
test.beforeEach(async ({ page }) => {
  await page.route("**/api/notifications/unread-count", (route) =>
    route.fulfill({ json: { unread: 0 } }),
  );
});

test("root opens login and registration remains available", async ({
  page,
}) => {
  await page.goto("/");
  await expect(
    page.getByRole("heading", { name: /Ainda faz orçamento/ }),
  ).toBeVisible();
  await page.getByRole("link", { name: /Entrar/ }).click();
  await expect(page).toHaveURL(/\/login$/);
  await expect(
    page.getByRole("heading", { name: "Bom ter você de volta." }),
  ).toBeVisible();
  await page.goto("/");
  await page.getByRole("link", { name: "Comece agora", exact: true }).click();
  await page.getByRole("button", { name: "Criar minha conta" }).click();
  await expect(page.getByText("Informe um e-mail válido.")).toBeVisible();
  await page.screenshot({
    path: "test-results/register-mobile.png",
    fullPage: true,
  });
});

test("authenticated profile flow with API fixtures, logout and protected routes", async ({
  page,
}) => {
  let business = {
    id: "test-business",
    name: "Studio Teste",
    document: "",
    email: "teste@example.com",
    phone: "",
    whatsApp: "",
    logoUrl: "",
    address: "",
  };
  await page.route("**/api/auth/register", async (route) => {
    const input = route.request().postDataJSON();
    expect(input.businessName).toBe("Studio Teste");
    await route.fulfill({
      json: {
        accessToken: "fixture-token",
        name: input.name,
        expiresAt: new Date(Date.now() + 1800000).toISOString(),
      },
    });
  });
  await page.route("**/api/business", async (route) => {
    expect(route.request().headers().authorization).toBe(
      "Bearer fixture-token",
    );
    if (route.request().method() === "PUT")
      business = { ...business, ...route.request().postDataJSON() };
    await route.fulfill({ json: business });
  });
  await page.route("**/api/dashboard/summary", (route) =>
    route.fulfill({
      json: {
        month: "2026-09-01",
        totalQuoted: 0,
        approvedAmount: 0,
        pendingAmount: 0,
        receivedAmount: 0,
        numberOfQuotes: 0,
        approvalRate: 0,
        recentQuotes: [],
        pendingCharges: [],
      },
    }),
  );
  await page.goto("/app");
  await expect(page).toHaveURL(/login/);
  await page.goto("/register");
  await page
    .getByRole("textbox", { name: "Seu nome", exact: true })
    .fill("Josué");
  await page
    .getByRole("textbox", { name: "Nome da empresa" })
    .fill("Studio Teste");
  await page
    .getByRole("textbox", { name: "E-mail", exact: true })
    .fill("teste@example.com");
  await page.getByLabel("Senha", { exact: true }).fill("uma-senha-segura-2026");
  await page.getByRole("button", { name: "Criar minha conta" }).click();
  await expect(
    page.getByRole("heading", { name: /Visão geral/ }),
  ).toBeVisible();
  await page.screenshot({
    path: "test-results/workspace-desktop.png",
    fullPage: true,
  });
  await page.getByRole("link", { name: "Configurar empresa" }).click();
  await page
    .getByRole("textbox", { name: "Nome da empresa" })
    .fill("Studio Atualizado");
  await page.getByRole("button", { name: "Salvar alterações" }).click();
  await expect(page.getByText("Perfil atualizado.")).toBeVisible();
  await page.setViewportSize({ width: 390, height: 844 });
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await page.screenshot({
    path: "test-results/settings-mobile.png",
    fullPage: true,
  });
  await page.getByRole("button", { name: "Abrir menu" }).click();
  await page.getByRole("button", { name: "Sair", exact: true }).click();
  await expect(page).toHaveURL(/login/);
});

test("login reports API errors", async ({ page }) => {
  await page.route("**/api/auth/login", (route) =>
    route.fulfill({ status: 401, json: {} }),
  );
  await page.goto("/login");
  await page
    .getByRole("textbox", { name: "E-mail", exact: true })
    .fill("teste@example.com");
  await page.getByLabel("Senha", { exact: true }).fill("incorrect-password");
  await page.getByRole("button", { name: "Entrar", exact: true }).click();
  await expect(page.getByRole("alert")).toHaveText(
    "E-mail ou senha inválidos.",
  );
});

test("quote preview rounds cents without floating point drift", () => {
  expect(quotePreview([{ quantity: 1.0075, unitPrice: 10, discount: 0 }], 0).total).toBe(10.08);
  expect(quotePreview([{ quantity: 2.675, unitPrice: 1, discount: 0 }], 0).total).toBe(2.68);
  expect(quotePreview([{ quantity: .3333, unitPrice: 10, discount: .33 }], 1)).toEqual({ subtotal: 3.33, discounts: 1.33, total: 2 });
});
async function signedIn(page: Page, isAdmin = false) {
  // Registered first, so it only answers what the test does not mock: a local API must not end the fixture session.
  await page.route("**/api/**", (route) => route.fulfill({ status: 503, body: "" }));
  await page.route("**/api/auth/refresh", (route) =>
    route.fulfill({
      json: {
        accessToken: "fixture-token",
        name: "QA",
        isAdmin,
        expiresAt: new Date(Date.now() + 1800000).toISOString(),
      },
    }),
  );
  await page.route("**/api/business", (route) =>
    route.fulfill({ json: { id: "b1", name: "Studio Teste" } }),
  );
}
const agentPlan = {
  planCode: "agent",
  planName: "Agente",
  includesAgent: true,
  upgrade: null as { name: string; monthlyPrice: number } | null,
  aiAvailable: true,
  aiMessagesUsed: 3,
  monthlyAiMessages: 200,
  agentConversationsUsed: 12,
  monthlyAgentConversations: 200,
  whatsAppMessagesUsed: 40,
  monthlyWhatsAppMessages: 950,
  monthlyPrice: 79.9,
  whatsAppAvailable: true,
  webhookUrl: "https://orcai.test/api/webhooks/whatsapp",
  connection: {
    phoneNumberId: "1000",
    displayPhone: "+55 11 4000-0000",
    agentEnabled: true,
    agentInstructions: "Atendemos em São Paulo",
  },
};

test("essential plan: AI message replaces the text sent to WhatsApp", async ({
  page,
}) => {
  await signedIn(page);
  const publicToken = "a".repeat(64);
  let tone = "";
  await page.route("**/api/quotes/q1", (route) =>
    route.fulfill({
      json: {
        id: "q1",
        number: "ORC-000001",
        customerId: "c1",
        customerName: "Maria",
        customer: { name: "Maria", whatsApp: "11999998888" },
        business: { name: "Studio Teste" },
        issueDate: "2026-11-01",
        expirationDate: "2026-12-01",
        status: "Sent",
        subtotal: 500,
        discount: 0,
        total: 500,
        publicToken,
        items: [
          { id: "i1", description: "Serviço", quantity: 1, unitPrice: 500, discount: 0, total: 500 },
        ],
      },
    }),
  );
  await page.route("**/api/quotes/q1/send", (route) =>
    route.fulfill({ json: { publicToken, status: "Sent" } }),
  );
  let attempts = 0;
  await page.route("**/api/quotes/q1/ai-message", async (route) => {
    tone = route.request().postDataJSON().tone;
    attempts++;
    if (attempts === 1)
      return route.fulfill({
        status: 409,
        contentType: "application/problem+json",
        json: { detail: "A IA não respondeu agora." },
      });
    return route.fulfill({
      json: { message: "Olá Maria! Veja: https://orcai.test/q/x", remaining: 49 },
    });
  });
  await page.goto("/app/quotes/q1");
  await page.getByRole("button", { name: "Enviar / compartilhar" }).click();
  const message = page.getByRole("textbox", { name: "Mensagem para o cliente" });
  await expect(message).toHaveValue(/Preparei seu orçamento/);

  // A failure keeps the standard message usable.
  await page.getByRole("button", { name: "Melhorar com IA" }).click();
  await expect(page.getByText("A IA não respondeu agora.")).toBeVisible();
  await expect(message).toHaveValue(/Preparei seu orçamento/);

  await page.getByRole("combobox", { name: "Tom" }).click();
  await page.getByRole("option", { name: "Formal" }).click();
  await page.getByRole("button", { name: "Melhorar com IA" }).click();
  await expect(message).toHaveValue(/Olá Maria! Veja/);
  expect(tone).toBe("formal");
  await expect(page.getByText(/Restam 49 mensagens/)).toBeVisible();

  // What the user edits is what goes to WhatsApp.
  await message.fill("Texto revisado por mim");
  const href = await page.getByRole("link", { name: "Abrir WhatsApp" }).getAttribute("href");
  expect(decodeURIComponent(href!)).toContain("Texto revisado por mim");
  expect(href).toContain("5511999998888");
  await page.screenshot({ path: "test-results/ai-message-desktop.png" });
});

test("agent plan: connection form keeps the token write-only", async ({ page }) => {
  await signedIn(page);
  let saved: Record<string, unknown> = {};
  await page.route("**/api/plan", (route) => route.fulfill({ json: agentPlan }));
  await page.route("**/api/whatsapp/connection", async (route) => {
    saved = route.request().postDataJSON();
    await route.fulfill({ json: {} });
  });
  await page.goto("/app/plan");
  await expect(page.getByText(/^Plano Agente · R\$\s79,90\/mês$/)).toBeVisible();
  await expect(page.getByText("40 de 950")).toBeVisible();
  await expect(page.getByText(/Conectado: \+55 11 4000-0000/)).toBeVisible();
  await expect(page.getByText("12 de 200")).toBeVisible();
  await expect(page.getByLabel("Novo token de acesso (opcional)")).toHaveValue("");
  await page.getByLabel("O que o agente deve saber sobre a empresa").fill("Só em SP");
  await page.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByText("Configurações salvas.")).toBeVisible();
  expect(saved).toMatchObject({ phoneNumberId: "1000", accessToken: null, agentEnabled: true, agentInstructions: "Só em SP" });
  await page.screenshot({ path: "test-results/ai-plan-desktop.png", fullPage: true });
});

test("essential plan: no connection form", async ({ page }) => {
  await signedIn(page);
  await page.route("**/api/plan", (route) =>
    route.fulfill({ json: { ...agentPlan, planCode: "essential", planName: "Essencial", includesAgent: false, monthlyPrice: 24.9, connection: null, upgrade: { name: "Agente", monthlyPrice: 79.9 } } }),
  );
  await page.goto("/app/plan");
  await expect(page.getByText(/^Plano Essencial · /)).toBeVisible();
  await expect(page.getByText(/O plano Agente custa R\$\s79,90 por mês, sem cobrança da Meta/)).toBeVisible();
  await expect(page.getByRole("heading", { name: "Plano com agente" })).toBeVisible();
  await expect(page.getByText("WhatsApp da empresa")).toHaveCount(0);
  await expect(page.getByText("Conversas atendidas pelo agente")).toHaveCount(0);
});

test("agent plan: person sends by API and controls the agent", async ({ page }) => {
  await signedIn(page);
  let thread = {
    customer: { id: "c1", name: "Ana", phone: null, whatsApp: "5511999998888", email: null },
    whatsApp: { connected: true, agentEnabled: true, agentPaused: false, pauseReason: null as string | null, windowOpen: true, quotaReached: false },
    messages: [
      { id: "m1", direction: "Inbound", channel: "WhatsApp", text: "Quanto custa?", occurredAt: new Date().toISOString(), quoteId: null, isAgent: false },
      { id: "m2", direction: "Outbound", channel: "WhatsApp", text: "Segue o orçamento", occurredAt: new Date().toISOString(), quoteId: null, isAgent: true },
    ],
  };
  let sent = "";
  let popups = 0;
  page.on("popup", () => popups++);
  await page.route("**/api/plan", (route) => route.fulfill({ json: agentPlan }));
  await page.route("**/api/customers", (route) => route.fulfill({ json: [] }));
  await page.route("**/api/conversations?**", (route) => route.fulfill({ json: [] }));
  await page.route("**/api/conversations/c1", (route) => route.fulfill({ json: thread }));
  await page.route("**/api/whatsapp/c1/send", async (route) => {
    sent = route.request().postDataJSON().text;
    thread = { ...thread, whatsApp: { ...thread.whatsApp, agentPaused: true, pauseReason: "Você assumiu o atendimento" } };
    await route.fulfill({ status: 201, json: { sent: true } });
  });
  await page.route("**/api/whatsapp/c1/release", async (route) => {
    thread = { ...thread, whatsApp: { ...thread.whatsApp, agentPaused: false, pauseReason: null } };
    await route.fulfill({ json: { agentPaused: false } });
  });
  await page.goto("/app/conversations?customer=c1");
  await expect(page.getByText("Agente atendendo")).toBeVisible();
  await expect(page.getByText(/Agente de IA/)).toBeVisible();
  await page.getByRole("textbox", { name: "Mensagem" }).fill("Oi Ana, aqui é o João");
  await page.getByRole("button", { name: "Enviar pelo WhatsApp" }).click();
  await expect(page.getByText("Com você")).toBeVisible();
  expect(sent).toBe("Oi Ana, aqui é o João");
  expect(popups).toBe(0);
  await page.screenshot({ path: "test-results/ai-conversation-desktop.png", fullPage: true });
  await page.getByRole("button", { name: "Devolver ao agente" }).click();
  await expect(page.getByText("Agente atendendo")).toBeVisible();

  // Outside the window only the WhatsApp app can reach the customer.
  thread = { ...thread, whatsApp: { ...thread.whatsApp, windowOpen: false } };
  await page.reload();
  await expect(page.getByRole("button", { name: "Abrir WhatsApp e registrar" })).toBeVisible({ timeout: 8000 });

  // At the free cap the API is not offered even inside the window.
  thread = { ...thread, whatsApp: { ...thread.whatsApp, windowOpen: true, quotaReached: true } as typeof thread.whatsApp };
  await page.reload();
  await expect(page.getByText(/Limite gratuito deste mês atingido/)).toBeVisible({ timeout: 8000 });
  await expect(page.getByRole("button", { name: "Enviar pelo WhatsApp" })).toHaveCount(0);
});

test("administration: cost per plan, prices and platform settings come from the API", async ({ page, browser }) => {
  await signedIn(page, true);
  let planSet = "";
  let savedPlan: Record<string, unknown> = {};
  let savedSettings: Record<string, unknown> = {};
  const plans = [
    { code: "essential", name: "Essencial", description: "", badge: null, monthlyPrice: 24.9, monthlyAiMessages: 50, monthlyAgentConversations: 0, monthlyWhatsAppMessages: 0, includesAgent: false, isActive: true, sortOrder: 1, messageModelId: "m1", agentModelId: null },
    { code: "agent", name: "Agente", description: "", badge: null, monthlyPrice: 79.9, monthlyAiMessages: 200, monthlyAgentConversations: 150, monthlyWhatsAppMessages: 950, includesAgent: true, isActive: true, sortOrder: 2, messageModelId: "m1", agentModelId: "m1" },
  ];
  await page.route("**/api/admin/plans", (route) => route.fulfill({ json: plans }));
  await page.route("**/api/admin/plans/agent", async (route) => {
    savedPlan = route.request().postDataJSON();
    await route.fulfill({ json: savedPlan });
  });
  await page.route("**/api/admin/models", (route) =>
    route.fulfill({ json: [{ id: "m1", model: "gpt-teste", label: "Modelo teste", inputPricePerMillionUsd: 2, cachedInputPricePerMillionUsd: null, outputPricePerMillionUsd: 10, isActive: true, sortOrder: 1 }] }),
  );
  await page.route("**/api/admin/settings", async (route) => {
    if (route.request().method() === "PUT") savedSettings = route.request().postDataJSON();
    await route.fulfill({ json: { quoteMessagePrompt: "P1", agentPrompt: "P2", handoffMessage: "H", whatsAppGraphApiVersion: "", agentQuietSeconds: 3, agentBurstWaitSeconds: 12, agentHistorySize: 20, agentCatalogSize: 200, agentMaxAttempts: 3, agentMaxQuotesPerDay: 5, agentKnowledgeEntries: 40, usdToBrl: 5.15 } });
  });
  await page.route("**/api/admin/usage?**", (route) =>
    route.fulfill({
      json: {
        plans: [{ planCode: "agent", planName: "Agente", businesses: 1, aiMessages: 3, agentConversations: 40, estimatedCostUsd: 1.5, estimatedCostBrl: 7.73, averageCostUsd: 1.5, listRevenueBrl: 79.9 }],
        businesses: [{ id: "b1", name: "Empresa A", planCode: "agent", aiMessages: 3, agentConversations: 40, inputTokens: 1000, outputTokens: 100, estimatedCostUsd: 1.5 }],
      },
    }),
  );
  await page.route("**/api/admin/businesses/b1/plan", async (route) => {
    planSet = route.request().postDataJSON().planCode;
    await route.fulfill({ json: {} });
  });
  await page.route("**/api/admin/users?**", (route) =>
    route.fulfill({ json: { total: 0, blocked: 0, page: 1, pageSize: 30, items: [] } }),
  );
  await page.goto("/app/admin");
  await page.getByRole("tab", { name: "Uso e custo" }).click();
  await expect(page.getByText(/Agente · 1 empresa/)).toBeVisible();
  await page.getByRole("combobox", { name: "Plano" }).click();
  await page.getByRole("option", { name: "Essencial" }).click();
  await expect.poll(() => planSet).toBe("essential");
  await page.screenshot({ path: "test-results/admin-usage.png", fullPage: true });

  await page.getByRole("tab", { name: "Planos" }).click();
  await page.getByRole("button", { name: "Editar plano Agente" }).click();
  await page.getByRole("spinbutton", { name: "Preço mensal (R$)" }).fill("89.9");
  await page.screenshot({ path: "test-results/admin-plan-dialog.png" });
  await page.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  expect(savedPlan).toMatchObject({ code: "agent", monthlyPrice: 89.9 });

  await page.getByRole("tab", { name: "Modelos de IA" }).click();
  await expect(page.getByText(/gpt-teste · entrada 2/)).toBeVisible();

  await page.getByRole("tab", { name: "Plataforma" }).click();
  await page.getByRole("textbox", { name: "Versão da API da Meta" }).fill("v50.0");
  await page.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByText("Configurações salvas.")).toBeVisible();
  expect(savedSettings).toMatchObject({ whatsAppGraphApiVersion: "v50.0", agentPrompt: "P2" });
  await page.screenshot({ path: "test-results/admin-platform.png", fullPage: true });

  const context = await browser.newContext();
  const regular = await context.newPage();
  await signedIn(regular, false);
  await regular.route("**/api/notifications/unread-count", (route) => route.fulfill({ json: { unread: 0 } }));
  await regular.route("**/api/dashboard/summary", (route) => route.fulfill({ status: 500, json: {} }));
  await regular.goto("/app/admin");
  await expect(regular).toHaveURL(/\/app$/);
  await expect(regular.locator("aside").getByRole("link", { name: "Administração" })).toHaveCount(0);
  await context.close();
});

test("public prices come from the API and hide if it fails", async ({ page }) => {
  let fail = false;
  await page.route("**/api/public/plans", (route) =>
    fail
      ? route.fulfill({ status: 500, json: {} })
      : route.fulfill({ json: [{ code: "agent", name: "Agente", description: "Atende no WhatsApp", badge: "Mais completo", monthlyPrice: 89.9, monthlyAiMessages: 200, monthlyAgentConversations: 150, includesAgent: true }] }),
  );
  await page.goto("/");
  await expect(page.getByText(/R\$\s89,90/)).toBeVisible();
  await expect(page.getByText("Sem cobrança da Meta")).toBeVisible();
  await page.screenshot({ path: "test-results/landing-pricing.png", fullPage: true });
  fail = true;
  await page.reload();
  await expect(page.getByRole("heading", { name: /Ainda faz orçamento/ })).toBeVisible();
  await expect(page.getByRole("region", { name: "Planos" })).toHaveCount(0);
});

test("preferences: saved and used by the quote message", async ({ page }) => {
  await signedIn(page);
  let saved: Record<string, unknown> = {};
  let settings = { defaultQuoteValidityDays: 7, defaultQuoteNotes: null as string | null, quoteMessageTemplate: "Olá, {cliente}: {link}", agentName: "atendente", agentTone: "cordial", leadStaleHours: 24, reactivationNoResponseDays: 7, reactivationLostWindowDays: 180, reactivationReturnDays: 90, quoteExpiringDays: 2, appointmentReminderHours: 24 };
  let knowledge = [{ id: "k1", title: "Horário", content: "Das 8h às 18h" }];
  await page.route("**/api/business/settings", async (route) => {
    if (route.request().method() === "PUT") {
      saved = route.request().postDataJSON();
      settings = { ...settings, ...saved };
    }
    await route.fulfill({ json: settings });
  });
  await page.route("**/api/knowledge", async (route) => {
    if (route.request().method() === "POST") knowledge = [...knowledge, { id: "k2", ...route.request().postDataJSON() }];
    await route.fulfill({ json: knowledge });
  });
  await page.goto("/app/preferences");
  await page.getByRole("spinbutton", { name: "Validade padrão (dias)" }).fill("30");
  await page.getByRole("textbox", { name: "Mensagem padrão de envio" }).fill("Oi {cliente}, valor {valor}: {link}");
  await page.getByRole("button", { name: "Salvar preferências" }).click();
  await expect(page.getByText("Preferências salvas.")).toBeVisible();
  expect(saved).toMatchObject({ defaultQuoteValidityDays: 30, agentTone: "cordial" });
  await expect(page.getByText("Das 8h às 18h")).toBeVisible();
  await page.getByRole("textbox", { name: "Título" }).fill("Área");
  await page.getByRole("textbox", { name: "Conteúdo" }).fill("Zona sul");
  await page.getByRole("button", { name: "Adicionar informação" }).click();
  await expect(page.getByText("Zona sul")).toBeVisible();
  await page.screenshot({ path: "test-results/preferences.png", fullPage: true });

  const publicToken = "b".repeat(64);
  await page.route("**/api/quotes/q2", (route) =>
    route.fulfill({ json: { id: "q2", number: "ORC-000002", customerId: "c1", customerName: "Maria", customer: { name: "Maria", whatsApp: "11999998888" }, business: { name: "Studio" }, issueDate: "2026-11-01", expirationDate: "2026-12-01", status: "Sent", subtotal: 500, discount: 0, total: 500, publicToken, items: [{ id: "i1", description: "Serviço", quantity: 1, unitPrice: 500, discount: 0, total: 500 }] } }),
  );
  await page.route("**/api/quotes/q2/send", (route) => route.fulfill({ json: { publicToken, status: "Sent" } }));
  await page.goto("/app/quotes/q2");
  await page.getByRole("button", { name: "Enviar / compartilhar" }).click();
  await expect(page.getByRole("textbox", { name: "Mensagem para o cliente" })).toHaveValue(new RegExp("^Oi Maria, valor R\\$\\s500,00: .*/q/" + publicToken + "$"));

  await page.route("**/api/customers", (route) => route.fulfill({ json: [] }));
  await page.route("**/api/products", (route) => route.fulfill({ json: [] }));
  await page.goto("/app/quotes/new");
  const expected = new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date(Date.now() + 30 * 86400000));
  await expect(page.getByLabel("Validade")).toHaveValue(expected);
});

test("sent quote: renew the validity and cancel it", async ({ page }) => {
  await signedIn(page);
  const quote = { id: "q3", number: "ORC-000003", customerId: "c1", customerName: "Maria", customer: { name: "Maria" }, business: { name: "Studio" }, issueDate: "2026-11-01", expirationDate: "2026-11-02", status: "Expired", subtotal: 500, discount: 0, total: 500, publicToken: "c".repeat(64), items: [{ id: "i1", description: "Serviço", quantity: 1, unitPrice: 500, discount: 0, total: 500 }] };
  let renewedTo = "";
  await page.route("**/api/quotes/q3", (route) => route.fulfill({ json: quote }));
  await page.route("**/api/quotes/q3/renew", (route) => {
    renewedTo = route.request().postDataJSON().expirationDate;
    Object.assign(quote, { status: "Sent", expirationDate: renewedTo });
    return route.fulfill({ json: quote });
  });
  await page.route("**/api/quotes/q3/cancel", (route) => {
    quote.status = "Cancelled";
    return route.fulfill({ json: quote });
  });
  await page.goto("/app/quotes/q3");
  await expect(page.getByRole("button", { name: "Enviar / compartilhar" })).toHaveCount(0);

  await page.getByRole("button", { name: "Renovar validade" }).click();
  await page.getByLabel("Nova validade").fill("2030-01-15");
  await page.getByRole("button", { name: "Confirmar renovação" }).click();
  await expect(page.getByRole("button", { name: "Enviar / compartilhar" })).toBeVisible();
  expect(renewedTo).toBe("2030-01-15");

  await page.getByRole("button", { name: "Cancelar orçamento" }).click();
  await page.getByRole("button", { name: "Confirmar cancelamento" }).click();
  await expect(page.getByRole("button", { name: "Cancelar orçamento" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Renovar validade" })).toHaveCount(0);
  await expect(page.getByText("Cancelado", { exact: true })).toBeVisible();
});

test("public link: cancelled quote cannot be answered and the PDF is offered", async ({ page }) => {
  const token = "d".repeat(64);
  await page.route("**/api/public/quotes/" + token, (route) =>
    route.fulfill({ json: { number: "ORC-000004", customerName: "Maria", business: { name: "Studio" }, issueDate: "2026-11-01", expirationDate: "2030-01-01", status: "Cancelled", subtotal: 500, discount: 0, total: 500, items: [{ description: "Serviço", quantity: 1, unitPrice: 500, discount: 0, total: 500 }] } }),
  );
  await page.goto("/q/" + token);
  await expect(page.getByText("cancelado pela empresa")).toBeVisible();
  await expect(page.getByRole("button", { name: "Aprovar orçamento" })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Baixar PDF" })).toHaveAttribute("href", "/api/public/quotes/" + token + "/pdf");
});

const googleToken = (email: string) =>
  `h.${Buffer.from(JSON.stringify({ email })).toString("base64url")}.s`;
const stubGoogle = async (page: Page) => {
  await page.route("**/accounts.google.com/**", (route) => route.abort());
  await page.route("**/api/auth/refresh", (route) => route.fulfill({ status: 401, json: {} }));
  await page.route("**/gsi/client*", (route) => route.fulfill({ contentType: "text/javascript", body: "" }));
  await page.addInitScript(() => {
    const stub = { accounts: { id: {
      initialize: (o: { callback: unknown }) => { (window as unknown as { googleCallback: unknown }).googleCallback = o.callback; },
      renderButton: (element: HTMLElement) => { element.textContent = "Google stub"; },
    } } };
    Object.defineProperty(window, "google", { value: stub });
  });
};
const chooseGoogleAccount = (page: Page, credential: string) =>
  page.evaluate((value) => (window as unknown as { googleCallback: (r: { credential: string }) => void }).googleCallback({ credential: value }), credential);

test("Google sign-in never asks for a business and points new accounts to sign-up", async ({ page }) => {
  await stubGoogle(page);
  await page.route("**/api/auth/google/signin", (route) => route.fulfill({ status: 404, body: "" }));
  await page.goto("/login");
  await expect(page.getByText("Google stub")).toBeVisible();
  await expect(page.getByLabel("Nome da empresa")).toHaveCount(0);
  await chooseGoogleAccount(page, googleToken("nova@example.com"));
  await expect(page.getByText("Esta conta Google ainda não tem cadastro.")).toBeVisible();
});

test("Google sign-in hands an unregistered account to sign-up without asking for it again", async ({ page }) => {
  await stubGoogle(page);
  const credential = googleToken("nova@example.com");
  await page.route("**/api/auth/google/signin", (route) => route.fulfill({ status: 404, body: "" }));
  await page.goto("/login");
  await expect(page.getByText("Google stub")).toBeVisible();
  await chooseGoogleAccount(page, credential);
  await page.getByRole("link", { name: "Criar conta com este Google" }).click();
  await expect(page).toHaveURL(/\/register$/);
  await expect(page.getByText("Conta Google conectada: nova@example.com")).toBeVisible();
  await expect(page.getByLabel("Senha")).toHaveCount(0);
  expect(await page.evaluate(() => JSON.stringify(history.state))).not.toContain(credential);
});

test("Google sign-up only asks for the business name", async ({ page }) => {
  await stubGoogle(page);
  const credential = googleToken("nova@example.com");
  let body: { credential: string; businessName: string } | undefined;
  await page.route("**/api/auth/google/signup", async (route) => {
    body = route.request().postDataJSON();
    await route.fulfill({ json: { accessToken: "t", expiresAt: "2099-01-01T00:00:00Z", name: "Nova" } });
  });
  await page.goto("/register");
  await expect(page.getByText("Google stub")).toBeVisible();
  await chooseGoogleAccount(page, credential);
  await expect(page.getByText("Conta Google conectada: nova@example.com")).toBeVisible();
  await expect(page.getByLabel("Senha")).toHaveCount(0);
  await page.getByRole("button", { name: "Criar minha conta" }).click();
  await expect(page.getByText("Informe o nome da empresa.")).toBeVisible();
  await page.getByLabel("Nome da empresa").fill("Studio Novo");
  await page.getByRole("button", { name: "Criar minha conta" }).click();
  await expect(page).toHaveURL(/\/app/);
  expect(body).toEqual({ credential, businessName: "Studio Novo" });
});

test("administration: lists users with their profile, blocks a standard user, never the admin", async ({ page }) => {
  await signedIn(page, true);
  await page.route("**/api/admin/plans", (route) => route.fulfill({ json: [
    { code: "essential", name: "Essencial" },
    { code: "agent", name: "Agente" },
  ] }));
  const person = (over: object) => ({ blockedAt: null, createdAt: "2026-11-01T12:00:00Z", usesGoogle: false, lastAccessAt: null, customers: 2, quotes: 3, planCode: "essential", ...over });
  const users = [
    person({ id: "u1", name: "Josue", email: "eaglejosue@gmail.com", isAdmin: true, businessId: "b1", businessName: "Orcai", usesGoogle: true }),
    person({ id: "u2", name: "Maria", email: "maria@example.com", isAdmin: false, businessId: "b2", businessName: "Studio Maria" }),
  ];
  const searches: string[] = [];
  await page.route("**/api/admin/users?**", (route) => {
    const term = new URL(route.request().url()).searchParams.get("search") ?? "";
    searches.push(term);
    return route.fulfill({ json: { total: users.length, blocked: 0, page: 1, pageSize: 30, items: users } });
  });
  let block: { url: string; body: unknown } | undefined;
  await page.route("**/api/admin/users/u2/block", async (route) => {
    block = { url: route.request().url(), body: route.request().postDataJSON() };
    await route.fulfill({ json: {} });
  });
  await page.goto("/app/admin");
  await expect(page.getByText("Admin geral")).toBeVisible();
  await expect(page.getByText("Usuário padrão")).toBeVisible();
  await expect(page.getByRole("button", { name: "Bloquear" })).toHaveCount(1);

  await page.getByRole("textbox", { name: /Buscar/ }).fill("maria");
  await expect.poll(() => searches.at(-1)).toBe("maria");

  await page.getByRole("button", { name: "Bloquear" }).click();
  await expect(page.getByRole("dialog")).toContainText("perde o acesso na hora");
  await page.screenshot({ path: "test-results/admin-users.png", fullPage: true });
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  expect(block?.body).toEqual({ blocked: true });
});

test("forgot password: the answer does not reveal the account and the link sets a new password", async ({ page }) => {
  await page.route("**/api/auth/forgot-password", (route) => route.fulfill({ status: 204, body: "" }));
  let reset: unknown;
  await page.route("**/api/auth/reset-password", async (route) => {
    reset = route.request().postDataJSON();
    await route.fulfill({ status: 204, body: "" });
  });
  await page.goto("/login");
  await page.getByRole("link", { name: "Esqueci minha senha" }).click();
  await page.getByLabel("E-mail").fill("dona@example.com");
  await page.getByRole("button", { name: "Enviar link" }).click();
  await expect(page.getByText("Se a conta existir")).toBeVisible();

  await page.goto("/reset-password?token=abc");
  await page.getByLabel("Nova senha", { exact: true }).fill("curta");
  await page.getByRole("button", { name: "Salvar nova senha" }).click();
  await expect(page.getByText("Use pelo menos 12 caracteres.")).toBeVisible();
  await page.getByLabel("Nova senha", { exact: true }).fill("uma-senha-segura-2026");
  await page.getByLabel("Confirmar nova senha").fill("uma-senha-segura-2026");
  await page.getByRole("button", { name: "Salvar nova senha" }).click();
  await expect(page.getByText("Senha atualizada.")).toBeVisible();
  expect(reset).toEqual({ token: "abc", newPassword: "uma-senha-segura-2026" });
});

test("login asks for the verification code when the account requires it", async ({ page }) => {
  const bodies: { totpCode?: string }[] = [];
  await page.route("**/api/auth/login", async (route) => {
    const body = route.request().postDataJSON();
    bodies.push(body);
    if (body.totpCode) await route.fulfill({ json: { accessToken: "t", expiresAt: "2099-01-01T00:00:00Z", name: "Dona" } });
    else await route.fulfill({ status: 400, json: { detail: "Informe o código de verificação.", errors: { totpCode: ["Informe o código de verificação."] } } });
  });
  await page.goto("/login");
  await expect(page.getByLabel("Código de verificação")).toHaveCount(0);
  await page.getByLabel("E-mail").fill("dona@example.com");
  await page.getByLabel("Senha").fill("uma-senha-segura-2026");
  await page.getByRole("button", { name: "Entrar", exact: true }).click();
  await page.getByLabel("Código de verificação").fill("123456");
  await page.getByRole("button", { name: "Entrar", exact: true }).click();
  await expect(page).toHaveURL(/\/app/);
  expect(bodies[1].totpCode).toBe("123456");
});

test("legal pages show the published text and never invent one", async ({ page }) => {
  await page.route("**/api/public/legal/privacy", (route) => route.fulfill({ json: { text: "## Dados\n\nColetamos o necessário.\n\n- Nome\n- E-mail", version: 2, publishedAt: "2026-11-01T12:00:00Z" } }));
  await page.route("**/api/public/legal/terms", (route) => route.fulfill({ json: { text: "", version: 0, publishedAt: null } }));
  await page.goto("/login");
  await page.getByRole("link", { name: "Política de privacidade" }).click();
  await expect(page.getByRole("heading", { name: "Dados" })).toBeVisible();
  await expect(page.getByRole("listitem").filter({ hasText: "E-mail" })).toBeVisible();
  await page.getByRole("link", { name: "Termos de uso" }).click();
  await expect(page.getByText("Este documento ainda não foi publicado.")).toBeVisible();
});

test("the theme choice applies at once and survives a reload", async ({ page }) => {
  await page.goto("/login");
  const background = () => page.evaluate(() => getComputedStyle(document.body).backgroundColor);
  const dark = await background();
  await page.getByRole("button", { name: "Usar tema claro" }).click();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "light");
  await expect.poll(background).not.toBe(dark);
  await page.reload();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "light");
  await expect(page.getByRole("button", { name: "Usar tema escuro" })).toBeVisible();
});
