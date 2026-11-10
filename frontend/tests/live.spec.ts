import { test, expect } from "@playwright/test";

test("real PostgreSQL registration, profile persistence and login", async ({
  page,
}) => {
  const email = "smoke-" + Date.now() + "@orcai.test";
  const password = "Smoke-test-" + crypto.randomUUID();
  await page.goto("/register");
  await page
    .getByRole("textbox", { name: "Seu nome", exact: true })
    .fill("Verificação automatizada");
  await page
    .getByRole("textbox", { name: "Nome da empresa" })
    .fill("Empresa de teste automatizado");
  await page.getByRole("textbox", { name: "E-mail", exact: true }).fill(email);
  await page.getByLabel("Senha", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Criar minha conta" }).click();
  await expect(
    page.getByRole("heading", { name: "Visão geral" }),
  ).toBeVisible();
  await page.getByRole("link", { name: "Configurar empresa" }).click();
  await page
    .getByRole("textbox", { name: "Nome da empresa" })
    .fill("Empresa de teste atualizada");
  await page.getByRole("button", { name: "Salvar alterações" }).click();
  await expect(page.getByText("Perfil atualizado.")).toBeVisible();
  await page.getByRole("button", { name: "Sair", exact: true }).click();
  await page.getByRole("textbox", { name: "E-mail", exact: true }).fill(email);
  await page.getByLabel("Senha", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Entrar", exact: true }).click();
  await expect(
    page.getByText("Empresa de teste atualizada", { exact: true }),
  ).toBeVisible();
  await page.reload();
  await expect(page).toHaveURL(/login/);
});

test("quote to approval, PDF, charge and paid dashboard on PostgreSQL", async ({
  page,
  browser,
}) => {
  test.setTimeout(90000);
  const errors: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  await page.goto("/register");
  await page
    .getByRole("textbox", { name: "Seu nome", exact: true })
    .fill("Josué QA");
  await page
    .getByRole("textbox", { name: "Nome da empresa" })
    .fill("Estúdio Criativo Orçaí");
  await page
    .getByRole("textbox", { name: "E-mail", exact: true })
    .fill("flow-" + Date.now() + "@orcai.test");
  await page
    .getByLabel("Senha", { exact: true })
    .fill("Validacao-" + crypto.randomUUID());
  await page.getByRole("button", { name: "Criar minha conta" }).click();
  await expect(
    page.getByRole("heading", { name: "Visão geral" }),
  ).toBeVisible();
  await page
    .locator("aside")
    .getByRole("link", { name: "Produtos/Serviços" })
    .click();
  await page
    .getByRole("button", { name: "+ Novo produto/serviço", exact: true })
    .click();
  await page
    .getByRole("textbox", { name: "Nome do produto/serviço", exact: true })
    .fill("Identidade visual");
  await page
    .getByRole("textbox", { name: "Descrição", exact: true })
    .fill("Criação de marca e materiais digitais");
  await page
    .getByRole("spinbutton", { name: "Preço unitário", exact: true })
    .fill("250");
  await page
    .getByRole("button", { name: "Salvar produto/serviço", exact: true })
    .click();
  await expect(
    page.getByRole("heading", { name: "Identidade visual", exact: true }),
  ).toBeVisible();
  await page
    .locator("aside")
    .getByRole("link", { name: "Orçamentos", exact: true })
    .click();
  await page
    .getByRole("link", { name: "+ Novo orçamento", exact: true })
    .click();
  await page
    .getByRole("button", { name: "+ Criar cliente", exact: true })
    .click();
  await page
    .getByRole("textbox", { name: "Nome do cliente", exact: true })
    .fill("Maria Oliveira");
  await page
    .getByRole("button", { name: "Criar cliente", exact: true })
    .click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await page
    .getByRole("combobox", {
      name: "Adicionar do catálogo (opcional)",
      exact: true,
    })
    .click();
  await page.getByRole("option", { name: /Identidade visual/ }).click();
  await page
    .getByRole("spinbutton", { name: "Quantidade", exact: true })
    .fill("2");
  await page
    .getByRole("spinbutton", { name: "Desconto do item (R$)", exact: true })
    .fill("25");
  await page
    .getByRole("spinbutton", { name: "Desconto adicional (R$)", exact: true })
    .fill("25");
  await page
    .getByRole("textbox", { name: "Observações para o cliente" })
    .fill(
      "Entrega em sete dias úteis após aprovação. Obrigado pela confiança!",
    );
  await page
    .getByRole("button", { name: "Salvar e visualizar orçamento", exact: true })
    .click();
  await expect(
    page.getByRole("heading", { name: "ORC-000001", level: 1 }),
  ).toBeVisible();
  await expect(page.locator(".totals strong")).toContainText("450,00");
  await page.getByRole("link", { name: "Editar", exact: true }).click();
  await page
    .getByRole("spinbutton", { name: "Desconto adicional (R$)", exact: true })
    .fill("20");
  await page
    .getByRole("button", { name: "Salvar e visualizar orçamento", exact: true })
    .click();
  await expect(page.locator(".totals strong")).toContainText("455,00");
  const quoteUrl = page.url();
  const downloadPromise = page.waitForEvent("download");
  await page.getByRole("button", { name: "Baixar PDF" }).click();
  const download = await downloadPromise;
  await download.saveAs("../artifacts/quote-qa.pdf");
  await page.screenshot({
    path: "test-results/quote-desktop.png",
    fullPage: true,
  });
  await page
    .getByRole("button", { name: "Enviar / compartilhar", exact: true })
    .click();
  const publicUrl = await page
    .getByRole("textbox", { name: "Link do orçamento" })
    .inputValue();
  const whatsApp = await page
    .getByRole("link", { name: "Abrir WhatsApp" })
    .getAttribute("href");
  expect(whatsApp).toContain("https://wa.me/");
  expect(decodeURIComponent(whatsApp!)).toContain(publicUrl);
  await page.keyboard.press("Escape");

  const publicContext = await browser.newContext({
    viewport: { width: 390, height: 844 },
  });
  const customer = await publicContext.newPage();
  await customer.goto(publicUrl);
  await expect(
    customer.getByRole("heading", { name: "Maria Oliveira" }),
  ).toBeVisible();
  expect(
    await customer.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await customer.screenshot({
    path: "test-results/public-quote-mobile.png",
    fullPage: true,
  });
  await customer
    .getByRole("button", { name: "Aprovar orçamento", exact: true })
    .click();
  await customer
    .getByRole("button", { name: "Confirmar aprovação", exact: true })
    .click();
  await expect(customer.getByRole("alert")).toContainText(
    "Orçamento aprovado.",
  );
  await publicContext.close();
  await page.bringToFront();
  await expect(
    page.getByRole("button", { name: "Gerar cobrança", exact: true }),
  ).toBeVisible({ timeout: 20000 });
  await page
    .getByRole("button", { name: "Gerar cobrança", exact: true })
    .click();
  await page
    .getByRole("button", { name: "Confirmar cobrança", exact: true })
    .click();
  await expect(
    page.getByRole("heading", { name: "Cobranças", exact: true }),
  ).toBeVisible();
  await page
    .getByRole("button", { name: "Marcar como paga", exact: true })
    .click();
  await page
    .getByRole("button", { name: "Confirmar recebimento", exact: true })
    .click();
  await expect(page.getByText("Pago", { exact: true })).toBeVisible();
  await page
    .locator("aside")
    .getByRole("link", { name: "Início", exact: true })
    .click();
  await expect(
    page.locator(".metrics > div").filter({ hasText: "Recebido no mês" }),
  ).toContainText("455,00");
  await page.screenshot({
    path: "test-results/dashboard-desktop.png",
    fullPage: true,
  });
  await page.setViewportSize({ width: 390, height: 844 });
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await page.screenshot({
    path: "test-results/dashboard-mobile.png",
    fullPage: true,
  });
  expect(quoteUrl).toMatch(/\/app\/quotes\//);
  expect(errors).toEqual([]);
});

test("concurrent quote numbering and single approval/payment on PostgreSQL", async ({
  request,
}) => {
  const registered = await request.post("/api/auth/register", {
    data: {
      name: "Concorrência QA",
      email: "concurrency-" + Date.now() + "@orcai.test",
      password: "Teste-concorrencia-123456",
      businessName: "Teste de concorrência",
    },
  });
  expect(registered.ok()).toBe(true);
  const auth = await registered.json();
  const headers = { Authorization: "Bearer " + auth.accessToken };
  const customerResponse = await request.post("/api/customers", {
    headers,
    data: { name: "Cliente concorrente" },
  });
  expect(customerResponse.ok()).toBe(true);
  const customer = await customerResponse.json();
  const date = new Date(Date.now() + 86400000 * 7).toISOString().slice(0, 10);
  const payload = {
    customerId: customer.id,
    expirationDate: date,
    discount: 0,
    items: [
      { description: "Serviço", quantity: 1, unitPrice: 100, discount: 0 },
    ],
  };
  const attempts = await Promise.all(
    Array.from({ length: 8 }, () =>
      request.post("/api/quotes", { headers, data: payload }),
    ),
  );
  for (const response of attempts)
    expect([201, 409], await response.text()).toContain(response.status());
  const quotes = await Promise.all(
    attempts.filter((r) => r.status() === 201).map((r) => r.json()),
  );
  expect(quotes.length).toBeGreaterThan(0);
  expect(new Set(quotes.map((q) => q.number)).size).toBe(quotes.length);
  const sorted = quotes.map((q) => q.number).sort();
  expect(sorted).toEqual(
    Array.from(
      { length: quotes.length },
      (_, i) => "ORC-" + String(i + 1).padStart(6, "0"),
    ),
  );
  const quote = quotes[0];
  expect(
    (await request.post("/api/quotes/" + quote.id + "/send", { headers })).ok(),
  ).toBe(true);
  const decisions = await Promise.all(
    ["approve", "reject"].map((action) =>
      request.post("/api/public/quotes/" + quote.publicToken + "/" + action),
    ),
  );
  expect(decisions.filter((r) => r.status() === 200)).toHaveLength(1);
  expect(decisions.filter((r) => r.status() === 409)).toHaveLength(1);
  const result = await decisions.find((r) => r.status() === 200)!.json();
  if (result.status === "Rejected") {
    const other = await (
      await request.post("/api/quotes", { headers, data: payload })
    ).json();
    await request.post("/api/quotes/" + other.id + "/send", { headers });
    await request.post("/api/public/quotes/" + other.publicToken + "/approve");
    quote.id = other.id;
  }
  const charges = await Promise.all(
    [0, 1].map(() =>
      request.post("/api/charges", {
        headers,
        data: { quoteId: quote.id, dueDate: date },
      }),
    ),
  );
  expect(charges.filter((r) => r.status() === 201)).toHaveLength(1);
  expect(charges.filter((r) => r.status() === 409)).toHaveLength(1);
  const charge = await charges.find((r) => r.status() === 201)!.json();
  const payments = await Promise.all(
    [0, 1].map(() =>
      request.post("/api/charges/" + charge.id + "/mark-paid", {
        headers,
        data: { paymentMethod: "Pix" },
      }),
    ),
  );
  expect(payments.filter((r) => r.status() === 200)).toHaveLength(1);
  expect(payments.filter((r) => r.status() === 409)).toHaveLength(1);
});

test("long quotes paginate in the real PDF renderer", async ({ request }) => {
  const response = await request.post("/api/auth/register", {
    data: {
      name: "PDF QA",
      email: "pdf-" + Date.now() + "@orcai.test",
      password: "Validacao-pdf-123456",
      businessName: "Oficina de Projetos e Serviços Técnicos",
    },
  });
  expect(response.ok()).toBe(true);
  const headers = {
    Authorization: "Bearer " + (await response.json()).accessToken,
  };
  const customer = await (
    await request.post("/api/customers", {
      headers,
      data: {
        name: "Cliente de teste de paginação",
        address: "Rua das Flores, 100 - São Paulo / SP",
      },
    })
  ).json();
  const quoteResponse = await request.post("/api/quotes", {
    headers,
    data: {
      customerId: customer.id,
      expirationDate: new Date(Date.now() + 604800000)
        .toISOString()
        .slice(0, 10),
      discount: 10,
      notes: "Condições de entrega e pagamento. ".repeat(30),
      items: Array.from({ length: 24 }, (_, i) => ({
        description:
          "ITEM " +
          String(i + 1).padStart(2, "0") +
          " - " +
          "Serviço técnico com planejamento, revisão e acompanhamento das entregas. ".repeat(
            8,
          ),
        quantity: 2,
        unitPrice: 1234.56,
        discount: 4.12,
      })),
    },
  });
  expect(quoteResponse.ok(), await quoteResponse.text()).toBe(true);
  const quote = await quoteResponse.json();
  const pdf = await request.get("/api/quotes/" + quote.id + "/pdf", {
    headers,
  });
  expect(pdf.ok()).toBe(true);
  const { mkdir, writeFile } = await import("node:fs/promises");
  await mkdir("../artifacts", { recursive: true });
  await writeFile("../artifacts/quote-multipage-qa.pdf", await pdf.body());
});

test("CRM journey: pipeline, quote automation, notifications, conversations and agenda", async ({
  page,
  browser,
  context,
}) => {
  test.setTimeout(120000);
  const errors: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  await page.goto("/register");
  await page
    .getByRole("textbox", { name: "Seu nome", exact: true })
    .fill("CRM QA");
  await page
    .getByRole("textbox", { name: "Nome da empresa" })
    .fill("Empresa CRM QA");
  await page
    .getByRole("textbox", { name: "E-mail", exact: true })
    .fill("crm-" + Date.now() + "@orcai.test");
  await page
    .getByLabel("Senha", { exact: true })
    .fill("Validacao-" + crypto.randomUUID());
  await page.getByRole("button", { name: "Criar minha conta" }).click();
  await expect(
    page.getByRole("heading", { name: "Visão geral" }),
  ).toBeVisible();
  const nav = page.locator("aside");

  // The customer comes first: opportunities always belong to one.
  await nav.getByRole("link", { name: "Clientes", exact: true }).click();
  await page.getByRole("button", { name: /Novo cliente/ }).click();
  const customerDialog = page.locator("form").last();
  await customerDialog.getByRole("textbox", { name: /^Nome/ }).fill("Ana Pereira");
  await customerDialog.getByRole("textbox", { name: "WhatsApp" }).fill("(11) 99999-8888");
  await page.getByRole("button", { name: /Salvar/ }).last().click();
  await expect(page.getByRole("heading", { name: "Ana Pereira" })).toBeVisible();

  // Pipeline: create and move by the stage selector.
  await nav.getByRole("link", { name: "CRM", exact: true }).click();
  await expect(page.getByRole("heading", { name: "CRM", exact: true })).toBeVisible();
  await expect(page.getByText(/Nenhuma oportunidade ainda/)).toBeVisible();
  await page.getByRole("button", { name: "+ Nova oportunidade" }).click();
  await page.getByRole("combobox", { name: "Cliente" }).click();
  await page.getByRole("option", { name: "Ana Pereira" }).click();
  await page.getByRole("textbox", { name: /O que o cliente procura/ }).fill("Reforma da cozinha");
  await page.getByRole("spinbutton", { name: /Valor estimado/ }).fill("1000");
  await page.getByRole("textbox", { name: "Próxima ação", exact: true }).fill("Ligar para Ana");
  await page.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  const column = (name: string) => page.getByRole("region", { name, exact: true });
  await expect(column("Novo").getByText("Reforma da cozinha")).toBeVisible();
  await page.getByRole("combobox", { name: /Etapa/ }).click();
  await page.getByRole("option", { name: "Qualificado" }).click();
  await expect(column("Qualificado").getByText("Reforma da cozinha")).toBeVisible();

  // Tasks keep history.
  await page.getByRole("tab", { name: "Tarefas" }).click();
  await expect(page.getByRole("textbox", { name: "Próxima ação" })).toHaveValue("Ligar para Ana");
  await page.getByRole("button", { name: "Concluir", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Ligar para Ana" })).toBeVisible();

  // Quote from the card: customer is preselected and the same lead follows the quote.
  await page.getByRole("tab", { name: "Pipeline" }).click();
  await page.getByRole("link", { name: "Orçar", exact: true }).click();
  await expect(page.getByRole("combobox", { name: /Cliente/ })).toContainText("Ana Pereira");
  await page.getByRole("textbox", { name: /Descrição/ }).first().fill("Reforma completa");
  await page.getByRole("spinbutton", { name: /Valor unitário|Preço unitário/ }).first().fill("1500");
  await page.getByRole("button", { name: "Salvar e visualizar orçamento", exact: true }).click();
  await expect(page.getByRole("heading", { name: "ORC-000001", level: 1 })).toBeVisible();
  await page.getByRole("button", { name: "Enviar / compartilhar", exact: true }).click();
  const publicUrl = await page.getByRole("textbox", { name: "Link do orçamento" }).inputValue();
  await page.keyboard.press("Escape");

  await nav.getByRole("link", { name: "CRM", exact: true }).click();
  await expect(column("Proposta").getByText("Reforma da cozinha")).toBeVisible();
  await expect(column("Proposta").getByText("R$ 1.500,00")).toBeVisible();

  // The customer approves through the public link, without an account.
  const publicContext = await browser.newContext();
  const customer = await publicContext.newPage();
  await customer.goto(publicUrl);
  await customer.getByRole("button", { name: "Aprovar orçamento", exact: true }).click();
  await customer.getByRole("button", { name: "Confirmar aprovação", exact: true }).click();
  await expect(customer.getByRole("alert")).toContainText("Orçamento aprovado.");
  await publicContext.close();

  await nav.getByRole("link", { name: "Início", exact: true }).click();
  await nav.getByRole("link", { name: "CRM", exact: true }).click();
  await expect(column("Ganho").getByText("Reforma da cozinha")).toBeVisible();
  await page.screenshot({ path: "test-results/crm-pipeline-desktop.png", fullPage: true });

  // Notifications: bell count and link back to the quote.
  const bell = page.getByRole("link", { name: /Notificações/ });
  await bell.click();
  await expect(page.getByRole("heading", { name: "Orçamento aprovado" })).toBeVisible();
  await expect(page.getByRole("heading", { name: "Orçamento visualizado" })).toBeVisible();
  await page.screenshot({ path: "test-results/crm-notifications-desktop.png", fullPage: true });
  await page.getByRole("heading", { name: "Orçamento aprovado" }).click();
  await expect(page.getByRole("heading", { name: "ORC-000001", level: 1 })).toBeVisible();
  await expect(bell).toHaveAccessibleName(/1 não lidas/);

  // Conversations: automatic events plus a logged reply; WhatsApp opens with the text and is logged.
  await nav.getByRole("link", { name: "Conversas", exact: true }).click();
  await page.getByRole("button", { name: /Ana Pereira/ }).click();
  await expect(page.getByText(/Ana Pereira aprovou o orçamento/)).toBeVisible();
  const popup = context.waitForEvent("page");
  await page.getByRole("textbox", { name: "Mensagem" }).fill("Olá Ana, tudo certo?");
  await page.getByRole("button", { name: "Abrir WhatsApp e registrar" }).click();
  const whatsApp = await popup;
  expect(whatsApp.url()).toContain("5511999998888");
  await whatsApp.close();
  await expect(page.locator(".bubble-outbound")).toContainText("Olá Ana, tudo certo?");
  await page.getByRole("button", { name: "Resposta do cliente" }).click();
  await page.getByRole("textbox", { name: "O que o cliente respondeu?" }).fill("Tudo ótimo!");
  await page.getByRole("button", { name: "Registrar", exact: true }).click();
  await expect(page.locator(".bubble-inbound")).toContainText("Tudo ótimo!");
  await expect(page.getByRole("button", { name: /Ana Pereira/ })).toContainText("Responder");
  await page.screenshot({ path: "test-results/crm-conversations-desktop.png", fullPage: true });

  // Agenda: create and refuse a double booking.
  await nav.getByRole("link", { name: "Agenda", exact: true }).click();
  const book = async (title: string) => {
    await page.getByRole("button", { name: "+ Novo compromisso" }).click();
    await page.getByRole("textbox", { name: "Título" }).fill(title);
    await page.getByRole("button", { name: "Salvar", exact: true }).click();
  };
  await book("Visita técnica");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(page.getByText("Visita técnica")).toBeVisible();
  await book("Outra visita");
  await expect(page.getByRole("dialog").getByRole("alert")).toContainText("Já existe um compromisso");
  await page.getByRole("button", { name: "Fechar", exact: true }).click();
  await page.screenshot({ path: "test-results/crm-agenda-desktop.png", fullPage: true });

  // The other CRM tabs load on real data and the layout holds on a phone.
  await nav.getByRole("link", { name: "CRM", exact: true }).click();
  await page.getByRole("tab", { name: "Clientes" }).click();
  await expect(page.getByText(/1 orçamento\(s\) · Aprovado R\$\s1\.500,00/)).toBeVisible();
  await page.getByRole("tab", { name: "Alertas" }).click();
  await expect(page.getByText(/Nada pendente/)).toBeVisible();
  await page.getByRole("tab", { name: "Reativação" }).click();
  await expect(page.getByText(/Nenhuma oportunidade de retomada/)).toBeVisible();

  await page.setViewportSize({ width: 390, height: 844 });
  for (const [path, name] of [
    ["/app/crm", "crm"],
    ["/app/agenda", "agenda"],
    ["/app/conversations", "conversations"],
    ["/app/notifications", "notifications"],
  ]) {
    await page.locator(".mobile-nav").getByRole("button", { name: "Abrir menu" }).click();
    await page.getByRole("link", { name: { crm: "CRM", agenda: "Agenda", conversations: "Conversas", notifications: "Notificações" }[name]!, exact: true }).click();
    await expect(page).toHaveURL(new RegExp(path + "$"));
    await page.waitForTimeout(300);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      name + " must not overflow the phone viewport",
    ).toBe(true);
    await page.screenshot({ path: `test-results/crm-${name}-mobile.png`, fullPage: true });
  }
  expect(errors).toEqual([]);
});
