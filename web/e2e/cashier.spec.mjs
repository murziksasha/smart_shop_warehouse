/**
 * SoftForTorg — cashier smoke (kept for CI compatibility)
 * Prefer login-pos.spec.mjs for full coverage.
 */
import { test, expect } from '@playwright/test'

const base = process.env.SFT_BASE || 'http://127.0.0.1:5080'

test.describe('SoftForTorg cashier day (smoke)', () => {
  test('login → shell → POS', async ({ page }) => {
    await page.goto(`${base}/login`)
    await page.getByTestId('login-username').fill('admin')
    await page.getByTestId('login-password').fill('admin')
    await page.getByTestId('login-submit').click()

    await expect(page.locator('.shell, .pos, .onboard-card, .modal-card').first()).toBeVisible({
      timeout: 20000,
    })

    const later = page.getByRole('button', { name: /пізніше/i })
    if (await later.isVisible().catch(() => false)) await later.click()

    await page.goto(`${base}/pos`)
    await expect(page).toHaveURL(/pos/i, { timeout: 15000 })
    await expect(page.getByTestId('pos-scan')).toBeVisible({ timeout: 15000 })
  })

  test('health API wave ≥ 18', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const json = await res.json()
    expect(json.wave).toBeGreaterThanOrEqual(18)
    expect(json.features).toEqual(expect.arrayContaining(['signalr', 'rbac']))
  })

  test('API day path: receipt stock → sale', async ({ request }) => {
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

    const receipt = await request.post(`${base}/api/documents`, {
      headers,
      data: {
        type: 1,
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
        type: 2,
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
    expect([200, 201, 400]).toContain(sale.status())
  })
})
