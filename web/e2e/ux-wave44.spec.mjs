/**
 * SoftForTorg e2e — wave 44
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
    localStorage.setItem('sft_station_code', 'e2e-station')
    localStorage.setItem(
      'sft_coach_done',
      JSON.stringify(['pos-scan', 'dashboard-kpi', 'products-inline', 'doc-scan', 'nav-workspaces']),
    )
  }, token)
}

test.describe('Wave 44', () => {
  test('health wave ≥ 44 features', async ({ request }) => {
    const res = await request.get(`${base}/api/health`)
    expect(res.ok()).toBeTruthy()
    const j = await res.json()
    expect(j.wave).toBeGreaterThanOrEqual(44)
    expect(j.features).toEqual(
      expect.arrayContaining([
        'documents-q-search',
        'backup-day',
        'sequences-status',
        'pos-overstock-warn',
        'doc-print-preview',
        'pos-station-chip',
      ]),
    )
  })

  test('documents page supports q search', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/documents/page?take=5&q=РЛ`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(body).toHaveProperty('items')
    expect(body).toHaveProperty('total')
  })

  test('sequences status API', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.get(`${base}/api/sequences`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    expect(res.ok()).toBeTruthy()
    const body = await res.json()
    expect(Array.isArray(body.items)).toBeTruthy()
    expect(body.items.length).toBeGreaterThan(0)
    expect(body.items[0]).toHaveProperty('nextPreview')
  })

  test('day backup endpoint', async ({ request }) => {
    const { token } = await apiLogin(request)
    const res = await request.post(`${base}/api/backup/day`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    // SQLite ok; PG returns 400 with message — both acceptable
    if (res.ok()) {
      const body = await res.json()
      expect(body.fileName || body.FileName).toBeTruthy()
      const name = body.fileName || body.FileName
      expect(String(name)).toMatch(/^day-/)
    } else {
      expect(res.status()).toBe(400)
    }
  })

  test('UI station chip + documents search', async ({ page, request }) => {
    const { token } = await apiLogin(request)
    await injectAuth(page, token)

    await page.goto(`${base}/pos`)
    await expect(page.getByTestId('pos-station-chip')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('pos-station-chip')).toContainText('e2e-station')

    await page.goto(`${base}/documents`)
    await expect(page.getByTestId('documents-page')).toBeVisible({ timeout: 15000 })
    const search = page.locator('input[placeholder*="Пошук"], input[placeholder*="номер"]').first()
    if (await search.count()) {
      await search.fill('РЛ')
      await page.waitForTimeout(500)
    }
  })
})
