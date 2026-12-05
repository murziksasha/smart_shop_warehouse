/**
 * SoftForTorg e2e — wave 41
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

test.describe('Wave 41', () => {
  test('health wave ≥ 41 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(41)
    expect(j.features).toEqual(
      expect.arrayContaining(['partners-export-all', 'day-checklist', 'palette-actions-v2', 'pos-close-confirm']),
    )
  })

  test('partners export-all', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/partners/export-all?max=100`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
  })

  test('day-checklist API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/ops/day-checklist`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('openShiftsCount')
    expect(body).toHaveProperty('salesCount')
    expect(body).toHaveProperty('suggested')
  })

  test('UI day wizard summary + partners export + palette actions', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/`)
    await expect(page.getByTestId('day-wizard')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('day-wizard-summary')).toBeVisible({ timeout: 10000 })

    await page.goto(`${base}/partners`)
    await expect(page.getByTestId('partners-export-xlsx')).toBeVisible({ timeout: 15000 })

    await page.keyboard.press('Control+k')
    await expect(page.getByTestId('command-palette')).toBeVisible({ timeout: 5000 })
    await page.getByTestId('command-palette-input').fill('inbox')
    await expect(page.getByText(/Сповіщення|Inbox/i).first()).toBeVisible({ timeout: 5000 })
  })
})
