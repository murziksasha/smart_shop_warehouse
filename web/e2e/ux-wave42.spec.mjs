/**
 * SoftForTorg e2e — wave 42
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

test.describe('Wave 42', () => {
  test('health wave ≥ 42 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(42)
    expect(j.features).toEqual(
      expect.arrayContaining(['sales-by-hour', 'search-boost', 'dash-quick-actions', 'partner-get-by-id']),
    )
  })

  test('sales-by-hour API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/reports/sales-by-hour`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(Array.isArray(body)).toBeTruthy()
    expect(body.length).toBe(24)
    expect(body[0]).toHaveProperty('hour')
    expect(body[0]).toHaveProperty('revenue')
  })

  test('open shifts list', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/cash/shifts/open`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    expect(Array.isArray(await res.json())).toBeTruthy()
  })

  test('search boost + partner get', async ({ request }) => {
    const { token } = await apiLogin(request)
    const partners = await request.get(`${base}/api/partners?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await partners.json()
    const p = Array.isArray(list) ? list[0] : list.items?.[0]
    if (p?.id) {
      const one = await request.get(`${base}/api/partners/${p.id}`, {
        headers: { Authorization: `Bearer ${token}` },
      })
      expect(one.ok()).toBeTruthy()
    }
    const search = await request.get(`${base}/api/search?q=a`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(search.ok()).toBeTruthy()
  })

  test('UI dash actions + reports hours + partners', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/`)
    await expect(page.getByTestId('dash-quick-actions')).toBeVisible({ timeout: 15000 })

    await page.goto(`${base}/reports?tab=hours`)
    await expect(page.getByTestId('report-tab-hours')).toBeVisible({ timeout: 15000 })
    await page.getByTestId('report-tab-hours').click()

    await page.goto(`${base}/partners`)
    await expect(page.getByTestId('partners-page')).toBeVisible({ timeout: 15000 })
  })
})
