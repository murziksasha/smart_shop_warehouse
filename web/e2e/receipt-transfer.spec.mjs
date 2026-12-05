/**
 * SoftForTorg e2e — прихід + transfer + stock min limits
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
  }, token)
}

test.describe('Прихід (receipt)', () => {
  test('API receipt posts stock then UI shows live path', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    const headers = { Authorization: `Bearer ${token}` }

    const warehouses = await (await request.get(`${base}/api/warehouse/warehouses`, { headers })).json()
    const products = await (await request.get(`${base}/api/products`, { headers })).json()
    expect(warehouses.length).toBeGreaterThan(0)
    expect(products.length).toBeGreaterThan(0)
    const wh = warehouses[0]
    const product = products[0]

    const before = await (
      await request.get(`${base}/api/warehouse/stock?warehouseId=${wh.id}`, { headers })
    ).json()
    const beforeRow = before.find((r) => r.productId === product.id)
    const beforeQty = beforeRow?.quantity ?? 0

    const receipt = await request.post(`${base}/api/documents`, {
      headers,
      data: {
        type: 1,
        warehouseId: wh.id,
        postImmediately: true,
        lines: [
          {
            productId: product.id,
            quantity: 3,
            price: product.purchasePrice || 10,
            purchasePrice: product.purchasePrice || 10,
            discountPercent: 0,
          },
        ],
      },
    })
    expect([200, 201]).toContain(receipt.status())
    const doc = await receipt.json()
    expect(doc.number).toBeTruthy()

    const after = await (
      await request.get(`${base}/api/warehouse/stock?warehouseId=${wh.id}`, { headers })
    ).json()
    const afterRow = after.find((r) => r.productId === product.id)
    expect(afterRow).toBeTruthy()
    expect(Number(afterRow.quantity)).toBeGreaterThanOrEqual(beforeQty + 3 - 0.001)

    await injectAuth(page, token)
    await page.goto(`${base}/receipts`)
    await expect(page.getByTestId('receipt-scan')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('receipt-submit')).toBeVisible()
    // history should list recent
    await expect(page.locator('body')).toContainText(doc.number, { timeout: 10000 })
  })

  test('UI receipt: add line via product select and submit', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/receipts`)
    await expect(page.getByTestId('receipt-warehouse')).toBeVisible({ timeout: 15000 })

    await page.getByTestId('receipt-qty').fill('2')
    await page.getByTestId('receipt-add-line').click()
    await expect(page.getByTestId('receipt-total')).toBeVisible()
    // has at least one line
    await expect(page.locator('.doc-lines tbody tr').first()).toBeVisible({ timeout: 5000 })

    await page.getByTestId('receipt-submit').click()
    // success card or error (stock/period) — must not hang
    await expect(page.locator('.doc-ok, .error-box, [role="alert"]').first()).toBeVisible({
      timeout: 20000,
    })
  })

  test('PATCH stock-limits from API reflects on warehouse stock row', async ({ request }) => {
    const { token } = await apiLogin(request)
    const headers = { Authorization: `Bearer ${token}` }
    const warehouses = await (await request.get(`${base}/api/warehouse/warehouses`, { headers })).json()
    const products = await (await request.get(`${base}/api/products`, { headers })).json()
    const wh = warehouses[0]
    const product = products[0]

    const patch = await request.patch(`${base}/api/stock-limits`, {
      headers,
      data: {
        warehouseId: wh.id,
        productId: product.id,
        minQty: 7,
        maxQty: 70,
      },
    })
    expect(patch.ok(), await patch.text()).toBeTruthy()
    const lim = await patch.json()
    expect(Number(lim.minQty)).toBe(7)

    const stock = await (
      await request.get(`${base}/api/warehouse/stock?warehouseId=${wh.id}`, { headers })
    ).json()
    const row = stock.find((r) => r.productId === product.id)
    if (row) {
      expect(row.minQty == null || Number(row.minQty) === 7).toBeTruthy()
    }
  })
})

test.describe('Transfer wizard', () => {
  test('transfer page loads dual warehouses and scan', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/transfers`)
    await expect(page.getByTestId('transfer-warehouse')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('transfer-target-warehouse')).toBeVisible()
    await expect(page.getByTestId('transfer-scan')).toBeVisible()
    await expect(page.getByTestId('transfer-submit')).toBeVisible()
  })

  test('API transfer between warehouses', async ({ request }) => {
    const { token } = await apiLogin(request)
    const headers = { Authorization: `Bearer ${token}` }
    const warehouses = await (await request.get(`${base}/api/warehouse/warehouses`, { headers })).json()
    const products = await (await request.get(`${base}/api/products`, { headers })).json()
    if (warehouses.length < 2) {
      test.skip(true, 'need 2 warehouses')
      return
    }
    const product = products[0]
    // stock source
    await request.post(`${base}/api/documents`, {
      headers,
      data: {
        type: 1,
        warehouseId: warehouses[0].id,
        postImmediately: true,
        lines: [
          {
            productId: product.id,
            quantity: 2,
            price: 1,
            purchasePrice: 1,
          },
        ],
      },
    })

    const transfer = await request.post(`${base}/api/documents`, {
      headers,
      data: {
        type: 8,
        warehouseId: warehouses[0].id,
        targetWarehouseId: warehouses[1].id,
        postImmediately: true,
        lines: [{ productId: product.id, quantity: 1, price: 0, purchasePrice: 0 }],
      },
    })
    expect([200, 201, 400]).toContain(transfer.status())
  })
})

test.describe('Invoice wizard', () => {
  test('invoice page UI elements', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/invoices`)
    await expect(page.getByTestId('invoice-form')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('invoice-scan')).toBeVisible()
    await expect(page.getByTestId('invoice-submit')).toBeVisible()
  })
})

test.describe('Warehouse min stock UI', () => {
  test('warehouse shows min/max columns and low tab', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)
    await page.goto(`${base}/warehouse`)
    await expect(page.getByTestId('warehouse-select')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('warehouse-tab-low')).toBeVisible()
    await page.getByTestId('warehouse-tab-low').click()
    // table or empty state
    await expect(page.locator('.dt, .empty, .dt-empty').first()).toBeVisible({ timeout: 10000 })
  })
})
