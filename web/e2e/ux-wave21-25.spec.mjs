/**
 * SoftForTorg e2e — waves 21–25 (consistency, catalog page API, POS next, brand server, mobile inv)
 */
import { test, expect } from '@playwright/test'

const base = process.env.SFT_BASE || 'http://127.0.0.1:5080'
const loginName = process.env.SFT_LOGIN || 'admin'
const password = process.env.SFT_PASSWORD || 'admin'

async function apiLogin(request) {
  const res = await request.post(`${base}/api/auth/login`, {
    data: { login: loginName, password },
  })
  expect(res.ok(), `login ${res.status()}`).toBeTruthy()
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

test.describe('Wave 21–25 API', () => {
  test('health wave ≥ 25 and new features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(25)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'products-page-api',
        'brand-server',
        'pos-quick-items',
        'ui-consistency',
      ]),
    )
  })

  test('products/page returns envelope', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/products/page?skip=0&take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
    expect(Array.isArray(body.items)).toBeTruthy()
    expect(typeof body.total).toBe('number')
    expect(body.take).toBe(5)
  })

  test('stock/page returns envelope', async ({ request }) => {
    const { token } = await apiLogin(request)
    const headers = { Authorization: `Bearer ${token}` }
    const wh = await (await request.get(`${base}/api/warehouse/warehouses`, { headers })).json()
    const wid = wh[0]?.id
    const res = await request.get(
      `${base}/api/warehouse/stock/page?skip=0&take=10${wid ? `&warehouseId=${wid}` : ''}`,
      { headers },
    )
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
  })

  test('brand GET public + PUT authenticated', async ({ request }) => {
    const get0 = await request.get(`${base}/api/company/brand`)
    expect(get0.ok()).toBeTruthy()
    const before = await get0.json()
    expect(before.name).toBeTruthy()

    const { token } = await apiLogin(request)
    const put = await request.put(`${base}/api/company/brand`, {
      headers: { Authorization: `Bearer ${token}` },
      data: {
        name: 'E2E Brand Shop',
        mark: 'E2',
        accent: '#0ea5e9',
        logoDataUrl: '',
      },
    })
    expect(put.ok(), await put.text()).toBeTruthy()
    const after = await put.json()
    expect(after.name).toBe('E2E Brand Shop')
    expect(after.mark).toBe('E2')

    // restore soft
    await request.put(`${base}/api/company/brand`, {
      headers: { Authorization: `Bearer ${token}` },
      data: {
        name: before.name || 'Торг Софт',
        mark: before.mark || 'ТС',
        accent: before.accent || '',
        logoDataUrl: before.logoDataUrl || '',
      },
    })
  })
})

test.describe('Wave 21–25 UI', () => {
  test('partners + documents page headers', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/partners`)
    await expect(page.getByTestId('partners-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('page-header').first()).toBeVisible()
    await expect(page.getByTestId('filter-bar')).toBeVisible()

    await page.goto(`${base}/documents`)
    await expect(page.getByTestId('documents-page')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('page-header').first()).toBeVisible()
  })

  test('products server pager UI', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/products`)
    await expect(page.getByTestId('products-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('data-table')).toBeVisible()
    // server mode label in count
    await expect(page.locator('.dt-count')).toContainText(/рядків/i)
  })

  test('POS mode + denominations in pay drawer', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    const headers = { Authorization: `Bearer ${token}` }
    const products = await (await request.get(`${base}/api/products?take=1`, { headers })).json()
    const product = products[0]
    if (!product) return

    await page.goto(`${base}/pos`)
    await expect(page.getByTestId('pos-scan')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('pos-mode')).toBeVisible()
    const openBtn = page.getByTestId('pos-open-shift')
    if (await openBtn.isVisible().catch(() => false)) await openBtn.click()

    const code = product.barcode || product.article || product.name
    await page.getByTestId('pos-scan').fill(String(code))
    await page.getByTestId('pos-add').click()
    await page.waitForTimeout(500)

    const pay = page.getByTestId('pos-pay-cash')
    if (!(await pay.isEnabled())) return
    await pay.click()
    await expect(page.getByTestId('pos-pay-drawer')).toBeVisible()
    await expect(page.getByTestId('pos-denominations')).toBeVisible()
    await page.getByRole('button', { name: 'Без решти' }).click()
    await page.keyboard.press('Escape')
  })

  test('settings brand save button exists', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/settings`)
    await expect(page.getByTestId('settings-page')).toBeVisible({ timeout: 15000 })
    await page.getByRole('button', { name: 'Бренд' }).click()
    await expect(page.getByTestId('brand-settings')).toBeVisible()
    await expect(page.getByTestId('brand-save')).toContainText(/сервер/i)
  })

  test('mobile inventory page shell', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/mobile/inventory`)
    await expect(page.getByTestId('mobile-inventory')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('mobile-inv-scan')).toBeVisible()
    await expect(page.getByTestId('mobile-inv-post')).toBeVisible()
  })
})
