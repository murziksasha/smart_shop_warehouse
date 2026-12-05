/**
 * SoftForTorg e2e — wave 43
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

test.describe('Wave 43', () => {
  test('health wave ≥ 43 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(43)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'stock-by-product',
        'held-clear-all',
        'pos-cart-stock',
        'report-period-presets',
        'palette-recent',
      ]),
    )
  })

  test('stock by product API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (!p) test.skip(true, 'no products')
    const res = await request.get(`${base}/api/warehouse/stock/by-product/${p.id}`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('warehouses')
    expect(body).toHaveProperty('totalAvailable')
  })

  test('held clear-all endpoint', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.delete(`${base}/api/pos/held`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('removed')
  })

  test('UI report presets + pos customer display toggle', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/reports`)
    await expect(page.getByTestId('report-period-presets')).toBeVisible({ timeout: 15000 })

    await page.goto(`${base}/pos`)
    await expect(page.getByTestId('pos-customer-display')).toBeVisible({ timeout: 15000 })
  })
})
