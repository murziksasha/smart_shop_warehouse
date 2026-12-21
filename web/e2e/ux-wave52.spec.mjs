/**
 * SoftForTorg e2e — wave 52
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

test.describe('Wave 52', () => {
  test('health wave ≥ 52 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(52)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'stock-by-type',
        'receipt-share-text',
        'pos-favorites-user',
        'ops-snapshot',
      ]),
    )
  })

  test('stock-by-type API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/reports/stock-by-type`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('totalCost')
  })

  test('ops snapshot API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/ops/snapshot`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('drafts')
    expect(body).toHaveProperty('salesToday')
  })

  test('favorites get/put', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (!p) test.skip(true, 'no products')
    const put = await request.put(`${base}/api/pos/favorites`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { productIds: [p.id] },
    })
    expect(put.ok()).toBeTruthy()
    const get = await request.get(`${base}/api/pos/favorites`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(get.ok()).toBeTruthy()
    const body = await get.json()
    expect(body.productIds).toContain(p.id)
  })

  test('UI reports stock tab + dashboard ops', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/reports`)
    await page.getByTestId('report-tab-stock').click()
    await expect(page.getByTestId('report-stock-by-type')).toBeVisible({ timeout: 15000 })

    await page.goto(`${base}/`)
    await expect(page.getByTestId('dashboard-page')).toBeVisible({ timeout: 15000 })
    if (await page.getByTestId('ops-snapshot').count()) {
      await expect(page.getByTestId('ops-snapshot')).toBeVisible()
    }
  })
})
