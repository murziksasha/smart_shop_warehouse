/**
 * SoftForTorg e2e — waves 34–38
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

test.describe('Waves 34–38', () => {
  test('health wave ≥ 34 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(34)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'xlsx-import',
        'supplier-from-low',
        'documents-bulk-post',
        'pos-return-by-receipt',
        'stock-compare',
        'session-revoke-ui',
        'ci-quality',
      ]),
    )
  })

  test('products-rows dry-run import', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.post(
      `${base}/api/import-export/products-rows?dryRun=true&matchBy=barcode`,
      {
        headers: { Authorization: `Bearer ${token}` },
        data: [
          {
            barcode: '4820999999999',
            article: 'W34-TEST',
            name: 'Wave34 DryRun Product',
            unit: 'шт',
            purchasePrice: 5,
            retailPrice: 12,
            productType: 'Test',
          },
        ],
      },
    )
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body.dryRun).toBeTruthy()
    expect(body.created + body.updated).toBeGreaterThanOrEqual(1)
  })

  test('products-rows apply import', async ({ request }) => {
    const { token } = await apiLogin(request)
    const barcode = `4820${String(Date.now()).slice(-8)}`
    const res = await request.post(
      `${base}/api/import-export/products-rows?dryRun=false&matchBy=barcode`,
      {
        headers: { Authorization: `Bearer ${token}` },
        data: [
          {
            barcode,
            article: `ART-${barcode.slice(-4)}`,
            name: `Import ${barcode}`,
            unit: 'шт',
            purchasePrice: 3,
            retailPrice: 9,
          },
        ],
      },
    )
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body.dryRun).toBeFalsy()
    expect(body.created + body.updated).toBeGreaterThanOrEqual(1)
  })

  test('sale-lookup API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/pos/sale-lookup?take=5`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(Array.isArray(body)).toBeTruthy()
  })

  test('quick-items get/put', async ({ request }) => {
    const { token } = await apiLogin(request)
    const get0 = await request.get(`${base}/api/pos/quick-items?stationCode=e2e`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(get0.ok()).toBeTruthy()

    const products = await request.get(`${base}/api/products?take=2`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(products.ok()).toBeTruthy()
    const list = await products.json()
    const ids = (Array.isArray(list) ? list : list.items || []).slice(0, 2).map((p) => p.id)
    if (!ids.length) test.skip(true, 'no products')

    const put = await request.put(`${base}/api/pos/quick-items?stationCode=e2e`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { productIds: ids },
    })
    expect(put.ok()).toBeTruthy()
    const body = await put.json()
    expect(body.productIds.length).toBe(ids.length)
  })

  test('stock compare API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/warehouse/stock/compare?take=10`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('warehouses')
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
  })

  test('role templates + password policy', async ({ request }) => {
    const { token } = await apiLogin(request)
    const t = await request.get(`${base}/api/users/role-templates`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(t.ok()).toBeTruthy()
    const templates = await t.json()
    expect(templates.length).toBeGreaterThanOrEqual(3)

    const p = await request.get(`${base}/api/security/password-policy`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(p.ok()).toBeTruthy()
    const pol = await p.json()
    expect(pol.minLength).toBeGreaterThanOrEqual(8)
  })

  test('revoke sessions bumps token version', async ({ request }) => {
    const { token } = await apiLogin(request)
    const users = await request.get(`${base}/api/users`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(users.ok()).toBeTruthy()
    const list = await users.json()
    const cashier = list.find((u) => u.login === 'cashier') || list[0]
    expect(cashier).toBeTruthy()
    const rev = await request.post(`${base}/api/users/${cashier.id}/revoke-sessions`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(rev.ok()).toBeTruthy()
    const body = await rev.json()
    expect(body.tokenVersion).toBeGreaterThanOrEqual(1)
  })

  test('UI products import button + warehouse compare', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/products`)
    await expect(page.getByTestId('products-import-xlsx')).toBeVisible({ timeout: 15000 })

    await page.goto(`${base}/warehouse`)
    await page.getByTestId('warehouse-tab-compare').click()
    await expect(page.getByTestId('warehouse-compare')).toBeVisible({ timeout: 10000 })
  })

  test('UI POS return lookup + settings revoke', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/pos`)
    await page.getByTestId('pos-mode').getByText('Повернення').click()
    await expect(page.getByTestId('pos-return-lookup')).toBeVisible()

    await page.goto(`${base}/settings`)
    // open users tab if present
    const usersTab = page.getByRole('button', { name: /Користувачі/i })
    if (await usersTab.count()) {
      await usersTab.click()
      await expect(page.getByTestId('users-table')).toBeVisible({ timeout: 10000 })
    }
  })
})
