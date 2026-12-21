/**
 * SoftForTorg e2e — wave 53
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

test.describe('Wave 53', () => {
  test('health wave ≥ 53 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(53)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'period-status',
        'return-reasons',
        'supplier-payables',
        'sales-wow',
        'return-reason-comment',
      ]),
    )
  })

  test('periods status API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/periods/status`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('canPostToday')
    expect(body).toHaveProperty('message')
  })

  test('return reasons API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/pos/return-reasons`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(Array.isArray(body.items)).toBeTruthy()
    expect(body.items.length).toBeGreaterThan(0)
  })

  test('sales-wow API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/reports/sales-wow`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('current')
    expect(body).toHaveProperty('previous')
    expect(body).toHaveProperty('revenueDeltaPercent')
  })

  test('supplier-payables API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/reports/supplier-payables?take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('totalPayable')
  })

  test('UI return reasons + dashboard wow', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/pos`)
    await page.getByRole('button', { name: 'Повернення' }).click()
    await expect(page.getByTestId('pos-return-reasons')).toBeVisible({ timeout: 15000 })

    await page.goto(`${base}/`)
    await expect(page.getByTestId('dashboard-page')).toBeVisible({ timeout: 15000 })
    if (await page.getByTestId('sales-wow').count()) {
      await expect(page.getByTestId('sales-wow')).toBeVisible()
    }
    await expect(page.getByTestId('period-status-banner')).toBeVisible()
  })
})
