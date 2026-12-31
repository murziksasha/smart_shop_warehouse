/**
 * SoftForTorg e2e — wave 45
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

test.describe('Wave 45', () => {
  test('health wave ≥ 45 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(45)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'documents-bulk-cancel',
        'resolve-scan',
        'scale-barcode',
        'partner-balance-one',
        'audit-export-filters',
      ]),
    )
  })

  test('resolve-scan exact barcode', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (!p?.barcode) test.skip(true, 'no barcode product')
    const res = await request.get(`${base}/api/products/resolve-scan/${encodeURIComponent(p.barcode)}`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body.product).toBeTruthy()
    expect(body.source).toBeTruthy()
    expect(Number(body.quantity)).toBeGreaterThan(0)
  })

  test('bulk-cancel empty rejected', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.post(`${base}/api/documents/bulk-cancel`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { ids: [] },
    })
    expect(res.status()).toBe(400)
  })

  test('partner balance endpoint', async ({ request }) => {
    const { token } = await apiLogin(request)
    const partners = await request.get(`${base}/api/partners?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await partners.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (!p) test.skip(true, 'no partners')
    const res = await request.get(`${base}/api/partners/${p.id}/balance`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('receivable')
    expect(body).toHaveProperty('bonusBalance')
  })

  test('UI documents bulk cancel + audit filters', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/documents`)
    await expect(page.getByTestId('documents-page')).toBeVisible({ timeout: 15000 })
    // bulk cancel button present when can post (admin)
    await expect(page.getByTestId('documents-bulk-cancel')).toBeVisible()

    await page.goto(`${base}/audit`)
    await expect(page.getByTestId('audit-page')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('audit-entity-filter')).toBeVisible()
    await expect(page.getByTestId('audit-from')).toBeVisible()
    await expect(page.getByTestId('audit-export-csv')).toBeVisible()
  })
})
