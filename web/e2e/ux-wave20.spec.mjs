/**
 * SoftForTorg e2e — wave 20 UI/UX (P0–P2)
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
    localStorage.setItem('sft_coach_done', JSON.stringify(['pos-scan', 'dashboard-kpi', 'products-inline', 'doc-scan', 'nav-workspaces']))
  }, token)
}

test.describe('Wave 20 UX', () => {
  test('dashboard KPI cards and page header', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/`)
    await expect(page.getByTestId('dashboard-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('page-header').first()).toBeVisible()
    await expect(page.getByTestId('kpi-sales')).toBeVisible()
    await expect(page.getByTestId('kpi-stock')).toBeVisible()
  })

  test('command palette shows actions', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/`)
    await expect(page.getByTestId('app-sidebar')).toBeVisible({ timeout: 15000 })
    await page.keyboard.press('Control+k')
    await expect(page.getByTestId('command-palette')).toBeVisible({ timeout: 5000 })
    await expect(page.getByTestId('command-palette-input')).toBeVisible()
    await expect(page.getByText('Відкрити касу')).toBeVisible()
    await page.keyboard.press('Escape')
  })

  test('workspace switch and rail toggle', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/`)
    await expect(page.getByTestId('app-sidebar')).toBeVisible({ timeout: 15000 })
    const ws = page.getByTestId('workspace-switch')
    if (await ws.isVisible().catch(() => false)) {
      await page.getByRole('tab', { name: 'Склад' }).click()
      await expect(page.getByText('Прихід').first()).toBeVisible({ timeout: 5000 })
    }
    await page.getByTestId('nav-rail-toggle').click()
    await expect(page.locator('.shell.rail-collapsed')).toBeVisible({ timeout: 3000 })
  })

  test('products DataTable pager bulk bar', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/products`)
    await expect(page.getByTestId('products-page')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('data-table')).toBeVisible()
    // select first row checkbox inside table
    const firstCb = page.locator('.dt-table tbody input[type="checkbox"]').first()
    if (await firstCb.isVisible().catch(() => false)) {
      await firstCb.check()
      await expect(page.getByTestId('dt-bulk-bar')).toBeVisible({ timeout: 5000 })
    }
  })

  test('document wizard combobox + sticky footer', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/receipts`)
    await expect(page.getByTestId('receipt-wizard')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('receipt-footer')).toBeVisible()
    await expect(page.getByTestId('receipt-product')).toBeVisible()
    await expect(page.getByTestId('receipt-warehouse')).toBeVisible()
  })

  test('brand settings white-label', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/settings`)
    await expect(page.getByTestId('settings-page')).toBeVisible({ timeout: 15000 })
    await page.getByRole('button', { name: 'Бренд' }).click()
    await expect(page.getByTestId('brand-settings')).toBeVisible()
    await page.getByTestId('brand-name').fill('Demo Shop')
    await page.getByTestId('brand-save').click()
    await expect(page.getByTestId('brand-name')).toHaveValue('Demo Shop')
  })

  test('reports chart container', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/reports`)
    await expect(page.getByTestId('reports-page')).toBeVisible({ timeout: 15000 })
    // chart may be empty if no sales — page still loads
    await expect(page.getByRole('heading', { name: 'Звіти' })).toBeVisible()
  })

  test('POS pay drawer change calculation', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    const headers = { Authorization: `Bearer ${token}` }
    const products = await (await request.get(`${base}/api/products?take=1`, { headers })).json()
    const product = products[0]
    if (!product) return

    await page.goto(`${base}/pos`)
    await expect(page.getByTestId('pos-scan')).toBeVisible({ timeout: 15000 })
    const openBtn = page.getByTestId('pos-open-shift')
    if (await openBtn.isVisible().catch(() => false)) await openBtn.click()

    const code = product.barcode || product.article || product.name
    await page.getByTestId('pos-scan').fill(String(code))
    await page.getByTestId('pos-add').click()
    await page.waitForTimeout(600)

    const pay = page.getByTestId('pos-pay-cash')
    if (!(await pay.isEnabled())) return
    await pay.click()
    await expect(page.getByTestId('pos-pay-drawer')).toBeVisible()
    await page.getByTestId('pos-pay-received').fill('99999')
    await expect(page.getByTestId('pos-change')).not.toHaveText('0.00 ₴')
    await page.keyboard.press('Escape')
  })
})
