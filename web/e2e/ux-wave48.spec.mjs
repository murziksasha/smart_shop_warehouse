/**
 * SoftForTorg e2e — wave 48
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

test.describe('Wave 48', () => {
  test('health wave ≥ 48 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(48)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'stock-batch',
        'held-rename',
        'partner-quick-create',
        'movements-export-csv',
        'pos-qty-star',
      ]),
    )
  })

  test('stock batch API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=3`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const arr = Array.isArray(list) ? list : list.items || []
    if (!arr.length) test.skip(true, 'no products')
    const res = await request.post(`${base}/api/warehouse/stock/batch`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { productIds: arr.map((p) => p.id) },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(Array.isArray(body.items)).toBeTruthy()
    expect(body.items[0]).toHaveProperty('available')
  })

  test('partner quick create', async ({ request }) => {
    const { token } = await apiLogin(request)
    const name = `E2E Quick ${Date.now()}`
    const res = await request.post(`${base}/api/partners/quick`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { name },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body.name).toBe(name)
    expect(body.id).toBeTruthy()
  })

  test('movements export CSV', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/warehouse/movements/export?take=20`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const text = await res.text()
    expect(text).toContain('occurredAt')
  })

  test('UI pos partner quick + warehouse CSV', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/pos`)
    await expect(page.getByTestId('pos-partner-quick')).toBeVisible({ timeout: 15000 })

    await page.goto(`${base}/warehouse`)
    await page.getByRole('button', { name: 'Рух' }).click()
    await expect(page.getByTestId('warehouse-movements-export')).toBeVisible({ timeout: 10000 })
  })
})
