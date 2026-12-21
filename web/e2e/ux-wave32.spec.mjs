/**
 * SoftForTorg e2e — wave 32 (recovery codes API, xlsx buttons)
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
  if (body.requiresTwoFactor) test.skip(true, '2FA enabled')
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

test.describe('Wave 32', () => {
  test('health wave ≥ 32', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(32)
    expect(j.features).toEqual(
      expect.arrayContaining(['2fa-recovery-codes', 'xlsx-products', 'xlsx-warehouse']),
    )
  })

  test('2fa status includes recoveryCodesRemaining', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/auth/2fa/status`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('enabled')
    expect(body).toHaveProperty('recoveryCodesRemaining')
  })

  test('products excel button', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/products`)
    await expect(page.getByTestId('products-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('products-export-xlsx')).toBeVisible()
  })

  test('warehouse excel button', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/warehouse`)
    await expect(page.getByTestId('warehouse-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('warehouse-export-xlsx')).toBeVisible()
  })
})
