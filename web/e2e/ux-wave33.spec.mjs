/**
 * SoftForTorg e2e — wave 33 (audit page, export-all, webauthn endpoints)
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
  expect(body.token).toBeTruthy()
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

test.describe('Wave 33', () => {
  test('health wave ≥ 33', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(33)
    expect(j.features).toEqual(
      expect.arrayContaining(['webauthn', 'products-export-all', 'audit-page-api']),
    )
  })

  test('products export-all', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/products/export-all?max=100`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
    expect(Array.isArray(body.items)).toBeTruthy()
  })

  test('audit page API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/audit/page?skip=0&take=10`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
  })

  test('webauthn credentials list', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/webauthn/credentials`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(Array.isArray(body)).toBeTruthy()
  })

  test('audit UI page', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/audit`)
    await expect(page.getByTestId('audit-page')).toBeVisible({ timeout: 20000 })
  })

  test('products full excel button', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/products`)
    await expect(page.getByTestId('products-export-xlsx-all')).toBeVisible({ timeout: 20000 })
  })

  test('login shows passkey when supported', async ({ page }) => {
    await page.goto(`${base}/login`)
    // button may exist if PublicKeyCredential available in Chromium
    const btn = page.getByTestId('login-passkey')
    // not failing if browser lacks support in headless
    await expect(page.getByTestId('login-submit')).toBeVisible()
    if (await btn.count()) await expect(btn).toBeVisible()
  })
})
