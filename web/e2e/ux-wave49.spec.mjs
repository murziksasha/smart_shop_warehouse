/**
 * SoftForTorg e2e — wave 49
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

test.describe('Wave 49', () => {
  test('health wave ≥ 49 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(49)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'gift-cert-lookup',
        'search-rich',
        'shift-note',
        'top-products-today',
        'pos-gift-preview',
      ]),
    )
  })

  test('search rich API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/search/rich?q=а`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(Array.isArray(body)).toBeTruthy()
  })

  test('top-products-today API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/reports/top-products-today?take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
  })

  test('gift cert lookup missing', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/pos/gift-cert/NO-SUCH-CERT-XYZ`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.status()).toBe(404)
  })

  test('UI gift lookup + dashboard top', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/pos`)
    await page.getByRole('button', { name: /Ще…|бонуси/i }).click().catch(() => {})
    // open more pay if collapsed
    const more = page.getByRole('button', { name: /Ще/ })
    if (await more.count()) await more.first().click()
    await expect(page.getByTestId('pos-gift-lookup')).toBeVisible({ timeout: 15000 })

    await page.goto(`${base}/`)
    await expect(page.getByTestId('dashboard-page')).toBeVisible({ timeout: 15000 })
    // top strip optional if no sales today
    const top = page.getByTestId('top-products-today')
    if (await top.count()) await expect(top).toBeVisible()
  })
})
