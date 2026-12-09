import { defineConfig } from "vitest/config";

// Unit tests live in src/**/*.test.ts. The Playwright e2e specs (e2e/*.spec.ts)
// run under `playwright test`, not vitest — exclude them here.
export default defineConfig({
  test: {
    include: ["src/**/*.test.ts"],
    exclude: ["e2e/**", "node_modules/**", "dist/**"],
  },
});
