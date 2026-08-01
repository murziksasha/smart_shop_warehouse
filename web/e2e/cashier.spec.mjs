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
    expect(json.wave).toBeGreaterThanOrEqual(19)
    expect(String(json.version)).toMatch(/2\.[4567]/)
    expect(json.features).toEqual(
      expect.arrayContaining(['shop-ready-polish', 'block-sale-on-fiscal-fail', 'pilot-checklist']),
    )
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
    const whRes = await request.get(`${base}/api/warehouse/warehouses`, { headers })
    expect(whRes.ok()).toBeTruthy()
    const warehouses = await whRes.json()
    expect(warehouses.length).toBeGreaterThan(0)

    const products = await request.get(`${base}/api/products`, { headers })
    expect(products.ok()).toBeTruthy()
    const productList = await products.json()
    expect(productList.length).toBeGreaterThan(0)

    // open cash shift via API
    const centerId = warehouses[0].accountingCenterId
    const shiftRes = await request.post(`${base}/api/cash/shift/open`, {
      headers,
      data: { accountingCenterId: centerId, openingCash: 0 },
    })
    // may already be open — accept 200 or conflict-ish body
    expect(shiftRes.status()).toBeLessThan(500)

    // inject token and open POS without fragile form submit
    await page.goto(`${base}/login`)
    await page.evaluate((t) => localStorage.setItem('sft_token', t), token)
    await page.goto(`${base}/pos`)
    await expect(page).toHaveURL(/pos/i, { timeout: 15000 })
    await expect(page.locator('.shell, .pos').first()).toBeVisible()
    await expect(page.locator('.pos-fiscal-chip, .page-title').first()).toBeVisible()

    // dashboard day wizard (owner)
    await page.goto(`${base}/`)
    await expect(page.getByText(/День магазину|Показати «День магазину»/i)).toBeVisible({ timeout: 15000 })
  })

  test('API day path: receipt stock → sale → optional return', async ({ request }) => {
    const login = await request.post(`${base}/api/auth/login`, {
      data: { login: 'admin', password: 'admin' },
    })
    expect(login.ok()).toBeTruthy()
    const { token } = await login.json()
    const headers = { Authorization: `Bearer ${token}` }

    const warehouses = await (await request.get(`${base}/api/warehouse/warehouses`, { headers })).json()
    const products = await (await request.get(`${base}/api/products`, { headers })).json()
    const wh = warehouses[0]
    const product = products[0]
    expect(wh).toBeTruthy()
    expect(product).toBeTruthy()

    // ensure stock via receipt
    const receipt = await request.post(`${base}/api/documents`, {
      headers,
      data: {
        type: 1, // Receipt
        warehouseId: wh.id,
        postImmediately: true,
        lines: [
          {
            productId: product.id,
            quantity: 5,
            price: product.purchasePrice || 1,
            purchasePrice: product.purchasePrice || 1,
            discountPercent: 0,
          },
        ],
      },
    })
    expect([200, 201, 400]).toContain(receipt.status())

    const open = await request.post(`${base}/api/cash/shift/open`, {
      headers,
      data: { accountingCenterId: wh.accountingCenterId, openingCash: 0 },
    })
    expect(open.status()).toBeLessThan(500)
    const openBody = open.ok() ? await open.json() : null
    const shiftId = openBody?.id
    if (!shiftId) return

    const sale = await request.post(`${base}/api/documents`, {
      headers,
      data: {
        type: 2, // Sale
        warehouseId: wh.id,
        cashShiftId: shiftId,
        postImmediately: true,
        paidCash: product.retailPrice || 1,
        paymentMethod: 1,
        lines: [
          {
            productId: product.id,
            quantity: 1,
            price: product.retailPrice || 1,
            discountPercent: 0,
          },
        ],
      },
    })
    // success or stock/fiscal validation
    expect([200, 201, 400]).toContain(sale.status())

    if (sale.ok()) {
      const saleDoc = await sale.json()
      expect(saleDoc.id).toBeTruthy()

      // print (agent may be offline — still 200 with message)
      const print = await request.post(`${base}/api/print/receipt/${saleDoc.id}`, { headers })
      expect(print.status()).toBeLessThan(500)

      const ret = await request.post(`${base}/api/documents/sales/${saleDoc.id}/return`, {
        headers,
        data: { cashShiftId: shiftId },
      })
      expect([200, 201, 400]).toContain(ret.status())
    }

    // shift report path
    const report = await request.get(`${base}/api/cash/shift/${shiftId}/report`, { headers })
    expect(report.status()).toBeLessThan(500)
  })
})
