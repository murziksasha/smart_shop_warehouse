import { defineConfig } from '@playwright/test'

/**
 * SoftForTorg e2e — expects server serving SPA at baseURL
 * (dotnet run --project server after web build → wwwroot, or reverse proxy).
 * For Vite-only: SFT_BASE=http://127.0.0.1:5173 with API on 5080 + proxy.
 */
export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  expect: { timeout: 12_000 },
  retries: process.env.CI ? 1 : 0,
  fullyParallel: false,
  workers: 1,
  use: {
    baseURL: process.env.SFT_BASE || 'http://127.0.0.1:5080',
    headless: true,
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
    actionTimeout: 12_000,
  },
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report' }]],
})
