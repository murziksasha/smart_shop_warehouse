/**
 * SoftForTorg e2e — wave 39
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

test.describe('Wave 39', () => {
  test('health wave ≥ 39 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(39)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'partners-xlsx-import',
        'price-list-import',
        'product-duplicate',
        'pos-recent-sales',
        'ops-attention',
      ]),
    )
  })

  test('ops attention API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/ops/attention`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('draftDocuments')
    expect(body).toHaveProperty('failedFiscal')
  })

  test('partners-rows dry-run', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.post(`${base}/api/import-export/partners-rows?dryRun=true`, {
      headers: { Authorization: `Bearer ${token}` },
      data: [{ name: 'Wave39 Partner Dry', kind: 1, phone: '+380500000039' }],
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body.dryRun).toBeTruthy()
    expect(body.created + body.updated).toBeGreaterThanOrEqual(1)
  })

  test('price-list dry-run', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (!p) test.skip(true, 'no products')
    const res = await request.post(`${base}/api/import-export/price-list?dryRun=true`, {
      headers: { Authorization: `Bearer ${token}` },
      data: [{ barcode: p.barcode, retailPrice: p.retailPrice }],
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body.dryRun).toBeTruthy()
  })

  test('product duplicate', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (!p) test.skip(true, 'no products')
    const res = await request.post(`${base}/api/products/${p.id}/duplicate`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const copy = await res.json()
    expect(copy.name).toContain('копія')
    expect(copy.id).not.toBe(p.id)
  })

  test('recent sales API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/pos/recent-sales?take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    expect(Array.isArray(await res.json())).toBeTruthy()
  })

  test('UI partners import + products price list buttons', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/partners`)
    await expect(page.getByTestId('partners-import')).toBeVisible({ timeout: 15000 })
    await page.goto(`${base}/products`)
    await expect(page.getByTestId('products-price-list')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('product-duplicate').first()).toBeVisible({ timeout: 10000 })
  })
})
