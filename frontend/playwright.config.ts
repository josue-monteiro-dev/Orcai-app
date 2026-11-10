import { defineConfig, devices } from "@playwright/test";
const live = process.env.ORCAI_LIVE_URL;
export default defineConfig({
  testDir: "./tests",
  testMatch: live ? "**/live.spec.ts" : "**/foundation.spec.ts",
  // Customers are in Brazil: dates and money must render the same on any machine, including CI in UTC.
  use: { baseURL: live || "http://127.0.0.1:5173", trace: "retain-on-failure", timezoneId: "America/Sao_Paulo", locale: "pt-BR" },
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"] } }],
  webServer: live
    ? undefined
    : {
        command: "npm run dev -- --host 127.0.0.1",
        url: "http://127.0.0.1:5173",
        env: { VITE_GOOGLE_CLIENT_ID: "test-client" },
        reuseExistingServer: !process.env.CI,
      },
});
