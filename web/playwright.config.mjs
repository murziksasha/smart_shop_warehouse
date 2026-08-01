import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  retries: 0,
  use: {
    baseURL: process.env.SFT_BASE || 'http://127.0.0.1:5080',
    headless: true,
    screenshot: 'only-on-failure',
  },
  reporter: [['list']],
})
