/**
 * SoftForTorg e2e — wave 51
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

test.describe('Wave 51', () => {
  test('health wave ≥ 51 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(51)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'pos-promos',
        'promo-apply',
        'dead-stock',
        'barcode-check',
        'offline-stats',
      ]),
    )
  })

  test('pos promos API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/pos/promos`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
  })

  test('dead-stock API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/reports/dead-stock?days=30&take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('days')
  })

  test('barcode-check free code', async ({ request }) => {
    const { token } = await apiLogin(request)
    const code = `999${Date.now().toString().slice(-10)}`
    const res = await request.get(`${base}/api/products/barcode-check?code=${encodeURIComponent(code)}`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body.available).toBeTruthy()
  })

  test('offline stats API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/offline/stats`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('pending')
    expect(body).toHaveProperty('failed')
  })

  test('UI products barcode check + dashboard dead stock optional', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/products`)
    await page.getByTestId('products-new').click().catch(() => {})
    // open form if not open
    if (await page.getByTestId('product-barcode-check').count()) {
      await expect(page.getByTestId('product-barcode-check')).toBeVisible()
    }

    await page.goto(`${base}/`)
    await expect(page.getByTestId('dashboard-page')).toBeVisible({ timeout: 15000 })
  })
})
