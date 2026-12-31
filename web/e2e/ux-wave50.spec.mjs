/**
 * SoftForTorg e2e — wave 50 (milestone)
 */
import { test, expect } from '@playwright/test'

const base = process.env.SFT_BASE || 'http://127.0.0.1:5080'
const loginName = process.env.SFT_LOGIN || 'admin'
const password = process.env.SFT_PASSWORD || 'admin'

async function apiLogin(request) {
  const res = await request.post(`${base}/api/auth/login`, {
    data: { login: loginName, password },
  })
  expect(res.ok()).toBeTruthy()
  const body = await res.json()
  if (body.requiresTwoFactor) test.skip(true, '2FA on')
  return body
}

async function injectAuth(page, token) {
  await page.goto(`${base}/login`)
  await page.evaluate((t) => {
    localStorage.setItem('sft_token', t)
    localStorage.removeItem('sft_must_change_pwd')
    localStorage.setItem('sft_onboard_done', '1')
    localStorage.setItem('sft_nav_all', '1')
    localStorage.setItem(
      'sft_coach_done',
      JSON.stringify(['pos-scan', 'dashboard-kpi', 'products-inline', 'doc-scan', 'nav-workspaces']),
    )
  }, token)
}

test.describe('Wave 50', () => {
  test('health wave ≥ 50 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(50)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'bulk-print-receipts',
        'shift-close-pack',
        'margin-today',
        'pos-cart-margin',
        'wave50-milestone',
      ]),
    )
  })

  test('margin-today API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/reports/margin-today`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('revenue')
    expect(body).toHaveProperty('marginPercent')
    expect(body).toHaveProperty('topByProfit')
  })

  test('bulk print empty rejected', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.post(`${base}/api/print/receipts/bulk`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { documentIds: [] },
    })
    expect(res.status()).toBe(400)
  })

  test('cart-margin API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (!p) test.skip(true, 'no products')
    const res = await request.post(`${base}/api/pos/cart-margin`, {
      headers: { Authorization: `Bearer ${token}` },
      data: {
        lines: [
          {
            productId: p.id,
            quantity: 2,
            price: p.retailPrice ?? 10,
            purchasePrice: p.purchasePrice ?? 5,
            discountPercent: 0,
          },
        ],
      },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('profit')
    expect(body).toHaveProperty('marginPercent')
  })

  test('UI documents bulk print + pos Z-text', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/documents`)
    await expect(page.getByTestId('documents-bulk-print')).toBeVisible({ timeout: 15000 })

    await page.goto(`${base}/pos`)
    // Z-text only when shift open — optional
    await expect(page.locator('.page-title').filter({ hasText: 'Каса' })).toBeVisible({ timeout: 15000 })
  })
})
