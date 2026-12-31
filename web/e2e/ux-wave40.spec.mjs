/**
 * SoftForTorg e2e — wave 40 (inbox, document drawer, labels)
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

test.describe('Wave 40', () => {
  test('health wave ≥ 40 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(40)
    expect(j.features).toEqual(
      expect.arrayContaining(['notif-inbox', 'document-drawer', 'labels-preview', 'inv-auto-flush']),
    )
  })

  test('notifications page API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/notifications/page?skip=0&take=10`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
    expect(body).toHaveProperty('unread')
  })

  test('labels preview', async ({ request }) => {
    const { token } = await apiLogin(request)
    const products = await request.get(`${base}/api/products?take=2`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const list = await products.json()
    const arr = Array.isArray(list) ? list : list.items || []
    if (!arr.length) test.skip(true, 'no products')
    const res = await request.post(`${base}/api/print/labels/preview`, {
      headers: { Authorization: `Bearer ${token}` },
      data: { productIds: arr.map((p) => p.id), copies: 2 },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body.count).toBeGreaterThanOrEqual(2)
    expect(body).toHaveProperty('preview')
  })

  test('document summary', async ({ request }) => {
    const { token } = await apiLogin(request)
    const docs = await request.get(`${base}/api/documents?take=1`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(docs.ok()).toBeTruthy()
    const list = await docs.json()
    if (!list.length) test.skip(true, 'no docs')
    const res = await request.get(`${base}/api/documents/${list[0].id}/summary`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('number')
    expect(body).toHaveProperty('lines')
  })

  test('UI inbox + document drawer + labels copies', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/inbox`)
    await expect(page.getByTestId('inbox-page')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('inbox-refresh')).toBeVisible()

    await page.goto(`${base}/documents`)
    await expect(page.getByTestId('documents-page')).toBeVisible({ timeout: 15000 })
    const openBtn = page.getByTestId('document-open').first()
    if (await openBtn.count()) {
      await openBtn.click()
      await expect(page.getByTestId('document-drawer')).toBeVisible({ timeout: 8000 })
    }

    await page.goto(`${base}/products`)
    await expect(page.getByTestId('label-copies')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('labels-preview')).toBeVisible()
    await expect(page.getByTestId('labels-zpl-download')).toBeVisible()
  })
})
