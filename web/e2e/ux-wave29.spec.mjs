/**
 * SoftForTorg e2e — wave 29 (drafts, docs page, pin, excel, restore)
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

test.describe('Wave 29', () => {
  test('health wave ≥ 29', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(29)
    expect(j.features).toEqual(
      expect.arrayContaining(['documents-page-api', 'soft-lock-pin', 'brand-on-receipt', 'excel-export']),
    )
  })

  test('documents/page API envelope', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/documents/page?skip=0&take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
  })

  test('product archive + restore', async ({ request }) => {
    const { token } = await apiLogin(request)
    const headers = { Authorization: `Bearer ${token}` }
    const list = await (await request.get(`${base}/api/products?take=1`, { headers })).json()
    const p = list[0]
    if (!p) return
    const arch = await request.post(`${base}/api/products/${p.id}/archive`, { headers })
    expect(arch.ok()).toBeTruthy()
    const rest = await request.post(`${base}/api/products/${p.id}/restore`, { headers })
    expect(rest.ok()).toBeTruthy()
  })

  test('brand put reflects on receipt company field path', async ({ request }) => {
    const { token } = await apiLogin(request)
    const headers = { Authorization: `Bearer ${token}` }
    const put = await request.put(`${base}/api/company/brand`, {
      headers,
      data: { name: 'Wave29 Receipt Brand', mark: 'W9', accent: '#111827', logoDataUrl: '' },
    })
    expect(put.ok()).toBeTruthy()
    const brand = await (await request.get(`${base}/api/company/brand`)).json()
    expect(brand.name).toBe('Wave29 Receipt Brand')
  })

  test('documents UI + draft button on receipts', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/documents`)
    await expect(page.getByTestId('documents-page')).toBeVisible({ timeout: 20000 })
    await page.getByRole('button', { name: 'Чернетки' }).click()

    await page.goto(`${base}/receipts`)
    await expect(page.getByTestId('receipt-wizard')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('receipt-draft')).toBeVisible()
  })

  test('station PIN soft lock', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/settings`)
    await expect(page.getByTestId('settings-page')).toBeVisible({ timeout: 15000 })
    // system tab is default
    await expect(page.getByTestId('station-pin-settings')).toBeVisible()
    await page.getByTestId('station-pin-input').fill('1234')
    await page.getByTestId('station-pin-save').click()
    await page.getByRole('button', { name: /Заблокувати зараз/i }).click()
    await expect(page.getByTestId('soft-lock')).toBeVisible({ timeout: 5000 })
    await page.getByTestId('soft-lock-pin').fill('1234')
    await page.getByTestId('soft-lock-unlock').click()
    await expect(page.getByTestId('soft-lock')).toHaveCount(0)
  })

  test('reports excel button', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/reports`)
    await expect(page.getByTestId('reports-page')).toBeVisible({ timeout: 20000 })
    await expect(page.getByTestId('report-export-excel')).toBeVisible()
  })
})
