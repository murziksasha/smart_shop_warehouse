import { useEffect, useState } from 'react'
import { api, money } from '../api/client'

type DayRow = { day: string; checks: number; revenue: number; cost: number; profit: number; discount: number }
type ProdRow = { productId: string; productName: string; qty: number; revenue: number; cost: number; profit: number }

export function ReportsPage() {
  const [days, setDays] = useState<DayRow[]>([])
  const [products, setProducts] = useState<ProdRow[]>([])
  const [abc, setAbc] = useState<{ productName: string; revenue: number; sharePercent: number; class: string }[]>([])
  const [balances, setBalances] = useState<{ receivables: number; payables: number; items: any[] } | null>(null)
  const [top, setTop] = useState<{ name: string; qty: number; amount: number }[]>([])
  const [error, setError] = useState('')

  useEffect(() => {
    Promise.all([
      api<DayRow[]>('/api/reports/sales-by-day'),
      api<ProdRow[]>('/api/reports/sales-by-product'),
      api<{ productName: string; revenue: number; sharePercent: number; class: string }[]>('/api/reports/abc'),
      api<{ receivables: number; payables: number; items: any[] }>('/api/reports/partner-balances').catch(() => null),
      api<{ name: string; qty: number; amount: number }[]>('/api/reports/top-products?take=10').catch(() => []),
    ])
      .then(([d, p, a, b, t]) => {
        setDays(d)
        setProducts(p)
        setAbc(a)
        setBalances(b)
        setTop(t || [])
      })
      .catch((e) => setError(e.message))
  }, [])

  const totalRev = days.reduce((s, d) => s + d.revenue, 0)
  const totalProfit = days.reduce((s, d) => s + d.profit, 0)

  return (
    <div>
      <h1 className="page-title">Звіти</h1>
      <p className="page-sub">Продажі, собівартість, прибуток, дебіторка (30 днів)</p>
      {error && <div className="error-box">{error}</div>}

      <div className="grid-2" style={{ marginBottom: '1.25rem' }}>
        <div className="card">
          <div className="muted">Виручка</div>
          <div style={{ fontSize: '1.8rem', fontWeight: 700 }}>{money(totalRev)}</div>
        </div>
        <div className="card">
          <div className="muted">Прибуток (виручка − собівартість)</div>
          <div style={{ fontSize: '1.8rem', fontWeight: 700 }}>{money(totalProfit)}</div>
        </div>
        <div className="card">
          <div className="muted">Дебіторка (рахунки)</div>
          <div style={{ fontSize: '1.8rem', fontWeight: 700 }}>{money(balances?.receivables || 0)}</div>
        </div>
        <div className="card">
          <div className="muted">Кредиторка (приходи)</div>
          <div style={{ fontSize: '1.8rem', fontWeight: 700 }}>{money(balances?.payables || 0)}</div>
        </div>
      </div>

      {top.length > 0 && (
        <div className="card" style={{ marginBottom: '1.25rem', padding: 0 }}>
          <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>Топ продажів (хвиля 6)</h3>
          <table>
            <thead>
              <tr>
                <th>Товар</th>
                <th>К-сть</th>
                <th>Сума</th>
              </tr>
            </thead>
            <tbody>
              {top.map((r, i) => (
                <tr key={i}>
                  <td>{r.name}</td>
                  <td>{r.qty}</td>
                  <td>{money(r.amount)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <div className="card" style={{ padding: 0, marginBottom: '1.25rem' }}>
        <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>По днях</h3>
        <table>
          <thead>
            <tr>
              <th>День</th>
              <th>Чеків</th>
              <th>Виручка</th>
              <th>Собів.</th>
              <th>Прибуток</th>
              <th>Знижки</th>
            </tr>
          </thead>
          <tbody>
            {days.map((d) => (
              <tr key={d.day}>
                <td>{new Date(d.day).toLocaleDateString('uk-UA')}</td>
                <td>{d.checks}</td>
                <td>{d.revenue.toFixed(2)}</td>
                <td>{d.cost.toFixed(2)}</td>
                <td><strong>{d.profit.toFixed(2)}</strong></td>
                <td>{d.discount.toFixed(2)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {days.length === 0 && <div className="empty">Немає продажів за період</div>}
      </div>

      <div className="card" style={{ padding: 0, marginBottom: '1.25rem' }}>
        <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>Топ товарів</h3>
        <table>
          <thead>
            <tr>
              <th>Товар</th>
              <th>К-сть</th>
              <th>Виручка</th>
              <th>Прибуток</th>
            </tr>
          </thead>
          <tbody>
            {products.map((p) => (
              <tr key={p.productId}>
                <td>{p.productName}</td>
                <td>{p.qty}</td>
                <td>{p.revenue.toFixed(2)}</td>
                <td>{p.profit.toFixed(2)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div className="card" style={{ padding: 0 }}>
        <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>ABC-аналіз</h3>
        <table>
          <thead>
            <tr>
              <th>Клас</th>
              <th>Товар</th>
              <th>Виручка</th>
              <th>Частка %</th>
            </tr>
          </thead>
          <tbody>
            {abc.map((r, i) => (
              <tr key={i}>
                <td>
                  <strong>{r.class}</strong>
                </td>
                <td>{r.productName}</td>
                <td>{r.revenue.toFixed(2)}</td>
                <td>{r.sharePercent}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}
