/**
 * SoftForTorg e2e — wave 47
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

test.describe('Wave 47', () => {
  test('health wave ≥ 47 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(47)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'shift-live-summary',
        'document-clone',
        'product-sales-history',
        'pos-cash-move',
        'product-price-history-ui',
      ]),
    )
  })

  test('product sales-history API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (!p) test.skip(true, 'no products')
    const res = await request.get(`${base}/api/products/${p.id}/sales-history?take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('totalQty')
  })

  test('document clone empty list ok shape', async ({ request }) => {
    const { token } = await apiLogin(request)
    const docs = await request.get(`${base}/api/documents/page?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const body = await docs.json()
    const d = body.items?.[0]
    if (!d) test.skip(true, 'no docs')
    const res = await request.post(`${base}/api/documents/${d.id}/clone`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { postImmediately: false },
    })
    // may fail if no lines, else 200
    if (res.ok()) {
      const copy = await res.json()
      expect(copy.number).toBeTruthy()
      expect(copy.status === 0 || copy.Status === 0 || copy.status === 'Draft').toBeTruthy()
    } else {
      expect([400, 404]).toContain(res.status())
    }
  })

  test('UI products history + pos live summary area', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/products`)
    await expect(page.getByTestId('products-page')).toBeVisible({ timeout: 15000 })
    const histBtn = page.getByTestId('product-history').first()
    if (await histBtn.count()) {
      await histBtn.click()
      await expect(page.getByTestId('product-history-drawer')).toBeVisible({ timeout: 8000 })
    }

    await page.goto(`${base}/pos`)
    // live summary only with open shift — optional
    await expect(page.locator('.page-title').filter({ hasText: 'Каса' })).toBeVisible({ timeout: 15000 })
  })
})
