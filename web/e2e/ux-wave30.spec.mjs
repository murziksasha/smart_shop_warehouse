/**
 * SoftForTorg e2e — wave 30 (partners page, sales-by-store, telemetry ingest)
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
  return res.json()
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

test.describe('Wave 30', () => {
  test('health wave ≥ 30', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(30)
    expect(j.features).toEqual(
      expect.arrayContaining(['partners-page-api', 'sales-by-store', 'telemetry-ingest']),
    )
  })

  test('partners/page envelope', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/partners/page?skip=0&take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
  })

  test('sales-by-store report', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/reports/sales-by-store`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(Array.isArray(body)).toBeTruthy()
  })

  test('dashboard includes compare fields', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/dashboard`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('salesTodaySum')
    expect(body).toHaveProperty('salesYesterdaySum')
    expect(body).toHaveProperty('salesByStore')
  })

  test('telemetry ingest', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.post(`${base}/api/telemetry/events`, {
      headers: { Authorization: `Bearer ${token}` },
      data: {
        stationCode: 'E2E',
        events: [
          { t: Date.now(), name: 'e2e.wave30', path: '/admin', meta: { ok: true } },
          { t: Date.now(), name: 'pos.pay_success', path: '/pos' },
        ],
      },
    })
    expect(res.ok(), await res.text()).toBeTruthy()
    const body = await res.json()
    expect(body.accepted).toBeGreaterThanOrEqual(1)

    const sum = await request.get(`${base}/api/telemetry/summary?days=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(sum.ok()).toBeTruthy()
    const s = await sum.json()
    expect(s.total).toBeGreaterThanOrEqual(1)
  })

  test('partners UI page header', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/partners`)
    await expect(page.getByTestId('partners-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('data-table')).toBeVisible()
  })

  test('dashboard store compare or kpi', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/`)
    await expect(page.getByTestId('dashboard-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('kpi-sales')).toBeVisible()
  })
})
