import { defineConfig } from "@playwright/test";

// E2E config. Run the dev server (`npm run dev`) first, then `npm run test:e2e`.
// One-time browser install: `npx playwright install chromium`.
export default defineConfig({
  testDir: "./e2e",
  timeout: 60_000,
  use: {
    baseURL: "http://localhost:5173",
    viewport: { width: 1440, height: 900 },
  },
  webServer: {
    command: "npm run dev",
    url: "http://localhost:5173",
    reuseExistingServer: true,
    timeout: 60_000,
  },
});
