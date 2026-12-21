/**
 * SoftForTorg e2e — waves 26–28 (workflow, a11y chrome, telemetry)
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

test.describe('Wave 26–28', () => {
  test('health wave ≥ 28 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(28)
    expect(j.features).toEqual(
      expect.arrayContaining(['attention-inbox', 'local-telemetry', 'font-scale', 'day-wizard-api']),
    )
  })

  test('dashboard attention + day wizard + KPI deep link', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/`)
    await expect(page.getByTestId('dashboard-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('day-wizard')).toBeVisible()
    await expect(page.getByTestId('attention-list')).toBeVisible()
    await page.getByTestId('kpi-sales').click()
    await expect(page).toHaveURL(/reports/, { timeout: 10000 })
  })

  test('warehouse low deep link', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/warehouse?low=1`)
    await expect(page.getByTestId('warehouse-page')).toBeVisible({ timeout: 20000 })
  })

  test('products save view', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/products`)
    await expect(page.getByTestId('products-page')).toBeVisible({ timeout: 20000 })
    await page.getByTestId('products-search').fill('demo')
    await page.getByTestId('products-save-view').click()
    await expect(page.getByTestId('products-saved-views')).toBeVisible({ timeout: 5000 })
  })

  test('F1 contextual help focus trap', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/pos`)
    await expect(page.getByTestId('pos-scan')).toBeVisible({ timeout: 20000 })
    await page.keyboard.press('F1')
    await expect(page.getByTestId('shortcuts-help')).toBeVisible({ timeout: 5000 })
    await expect(page.getByText(/Каса \(POS\)/i)).toBeVisible()
    await page.keyboard.press('Escape')
  })

  test('admin usage telemetry panel', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.evaluate(() => {
      localStorage.setItem(
        'sft_metrics',
        JSON.stringify([
          { t: Date.now(), name: 'pos.pay_drawer_open', path: '/pos' },
          { t: Date.now(), name: 'pos.pay_success', path: '/pos' },
          { t: Date.now(), name: 'nav.command_palette', path: '/' },
        ]),
      )
    })
    await page.goto(`${base}/admin`)
    await expect(page.getByTestId('admin-page')).toBeVisible({ timeout: 20000 })
    await page.getByRole('button', { name: 'Використання' }).click()
    await expect(page.getByTestId('admin-usage')).toBeVisible()
    await expect(page.getByText('pos.pay_success')).toBeVisible()
  })
})
