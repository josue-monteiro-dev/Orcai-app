import { quotePreview } from "../src/format";
import { test, expect } from "@playwright/test";

test("landing and mobile registration have no horizontal overflow", async ({
  page,
}) => {
  await page.goto("/");
  await expect(
    page.getByRole("heading", { name: /Ainda faz orçamento/ }),
  ).toBeVisible();
  await page.screenshot({
    path: "test-results/landing-desktop.png",
    fullPage: true,
  });
  await page.setViewportSize({ width: 390, height: 844 });
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await page.screenshot({
    path: "test-results/landing-mobile.png",
    fullPage: true,
  });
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