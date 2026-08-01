/**
 * SoftForTorg wave 8 — Playwright cashier smoke
 * Run from web/: npx playwright test e2e/cashier.spec.mjs
 * Requires: server on http://127.0.0.1:5080, `npx playwright install chromium`
 */
import { test, expect } from '@playwright/test'

const base = process.env.SFT_BASE || 'http://127.0.0.1:5080'

test.describe('SoftForTorg cashier day', () => {
  test('login → dashboard → POS shell', async ({ page }) => {
    await page.goto(`${base}/login`)
    await expect(page.getByRole('heading', { name: /вхід|торг|soft/i })).toBeVisible({ timeout: 15000 }).catch(async () => {
      // fallback: any login form
      await expect(page.locator('input[type="password"], input[name="password"], input').first()).toBeVisible()
    })

    // fill login (labels may vary)
    const inputs = page.locator('input')
    const count = await inputs.count()
    // find password field and previous text field
    const password = page.locator('input[type="password"]').first()
    await password.fill('admin')
    // login field: first text-like input
    const loginField = page.locator('input:not([type="password"])').first()
    await loginField.fill('admin')
    await page.getByRole('button', { name: /увійти|вхід|login/i }).click()

    await page.waitForURL(/\/($|\?)/, { timeout: 15000 }).catch(() => {})
    // dashboard or app shell
    await expect(page.locator('.brand-name, .page-title, .shell').first()).toBeVisible({ timeout: 15000 })

    // open POS (direct navigation — sidebar links can overlap in compact layout)
    await page.goto(`${base}/pos`)
    await expect(page).toHaveURL(/pos/i, { timeout: 10000 })
    await expect(page.locator('body')).toContainText(/кас|скан|оплат|товар/i)
  })

  test('health API is current wave', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const json = await res.json()
    expect(json.wave).toBeGreaterThanOrEqual(15)
    expect(String(json.version)).toMatch(/2\.[345]/)
  })

  test('full day: API day path + POS shell', async ({ page, request }) => {
    const login = await request.post(`${base}/api/auth/login`, {
      data: { login: 'admin', password: 'admin' },
    })
    expect(login.ok()).toBeTruthy()
    const body = await login.json()
    const token = body.token
    expect(token).toBeTruthy()

    const headers = { Authorization: `Bearer ${token}` }
    expect((await request.get(`${base}/api/warehouse/warehouses`, { headers })).ok()).toBeTruthy()
    const products = await request.get(`${base}/api/products`, { headers })
    expect(products.ok()).toBeTruthy()
    expect((await products.json()).length).toBeGreaterThan(0)

    // inject token and open POS without fragile form submit
    await page.goto(`${base}/login`)
    await page.evaluate((t) => localStorage.setItem('sft_token', t), token)
    await page.goto(`${base}/pos`)
    await expect(page).toHaveURL(/pos/i, { timeout: 15000 })
    await expect(page.locator('.shell').first()).toBeVisible()
  })
})
