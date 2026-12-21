/**
 * SoftForTorg e2e — wave 31 (xlsx + 2fa setup API)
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
  // may require 2fa if already enabled in env
  if (body.requiresTwoFactor) {
    test.skip(true, '2FA already enabled on seed user')
  }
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

test.describe('Wave 31', () => {
  test('health wave ≥ 31', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(31)
    expect(j.features).toEqual(expect.arrayContaining(['totp-2fa', 'xlsx-export']))
  })

  test('2fa setup + status without enable', async ({ request }) => {
    const { token } = await apiLogin(request)
    const headers = { Authorization: `Bearer ${token}` }
    const st0 = await (await request.get(`${base}/api/auth/2fa/status`, { headers })).json()
    if (st0.enabled) {
      test.skip(true, '2FA already on')
      return
    }
    const setup = await request.post(`${base}/api/auth/2fa/setup`, { headers })
    expect(setup.ok(), await setup.text()).toBeTruthy()
    const body = await setup.json()
    expect(body.secret).toBeTruthy()
    expect(body.otpauthUrl).toContain('otpauth://totp/')
  })

  test('login requires2fa response shape when forced', async ({ request }) => {
    // normal login without 2fa still returns token
    const res = await request.post(`${base}/api/auth/login`, {
      data: { login: loginName, password },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    if (body.requiresTwoFactor) {
      expect(body.token == null || body.token === '').toBeTruthy()
    } else {
      expect(body.token).toBeTruthy()
    }
  })

  test('reports has excel button', async ({ page, request }) => {
    const body = await apiLogin(request)
    if (!body.token) return
    await injectAuth(page, body.token)
    await page.goto(`${base}/reports`)
    await expect(page.getByTestId('reports-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('report-export-excel')).toBeVisible()
  })

  test('settings shows 2fa panel', async ({ page, request }) => {
    const body = await apiLogin(request)
    if (!body.token) return
    await injectAuth(page, body.token)
    await page.goto(`${base}/settings`)
    await expect(page.getByTestId('settings-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('totp-settings')).toBeVisible()
  })
})
