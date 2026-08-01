import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api, type Doc, DocumentType, money } from '../api/client'
import { useAuth } from '../store/auth'
import { DayWizard } from '../components/DayWizard'

export function DashboardPage() {
  const { user } = useAuth()
  const [dash, setDash] = useState<any>(null)
  const [sales, setSales] = useState<Doc[]>([])
  const [notifs, setNotifs] = useState<any[]>([])
  const [dayClose, setDayClose] = useState<any>(null)
  const [health, setHealth] = useState('…')

  const isCashier = user?.roleCode === 'cashier' || user?.permissions?.includes('pos.use') && !user?.permissions?.includes('settings.manage')

  useEffect(() => {
    // Wave 15: role home — cashier goes straight to POS
    if (user?.roleCode === 'cashier') {
      window.location.replace('/pos')
      return
    }
    api<{ status: string; version?: string }>('/api/health')
      .then((h) => setHealth(`${h.status}${h.version ? ' · ' + h.version : ''}`))
      .catch(() => setHealth('error'))
    api('/api/dashboard').then(setDash).catch(() => setDash(null))
    api<Doc[]>(`/api/documents?type=${DocumentType.Sale}&take=5`).then(setSales).catch(() => setSales([]))
    api<any[]>('/api/notifications').then(setNotifs).catch(() => setNotifs([]))
    api('/api/reports/day-close').then(setDayClose).catch(() => setDayClose(null))
  }, [user?.roleCode])

  if (user?.roleCode === 'cashier') {
    return <div className="muted">Перехід на касу…</div>
  }

  return (
    <div>
      <h1 className="page-title">Огляд</h1>
      <p className="page-sub">
        {user?.displayName} · сервер: <strong>{health}</strong> · Ctrl+K — пошук
        {isCashier ? ' · роль каса' : ''}
      </p>

      <DayWizard />

      <div className="grid-2" style={{ marginBottom: '1.25rem' }}>
        <div className="card">
          <div className="muted">Продажі сьогодні</div>
          <div style={{ fontSize: '2rem', fontWeight: 700 }}>{money(dash?.salesTodaySum || 0)}</div>
          <div className="muted">{dash?.salesTodayCount || 0} чеків</div>
        </div>
        <div className="card">
          <div className="muted">Склад (собів.)</div>
          <div style={{ fontSize: '2rem', fontWeight: 700 }}>{money(dash?.stockValue || 0)}</div>
          <div className="muted">{dash?.skuWithStock || 0} позицій</div>
        </div>
        <div className="card">
          <div className="muted">Низькі залишки</div>
          <div style={{ fontSize: '2rem', fontWeight: 700 }}>{dash?.lowStockCount ?? '—'}</div>
          <Link to="/stock-limits">Мін. залишки →</Link>
        </div>
        <div className="card">
          <div className="muted">Відкриті зміни / сповіщення</div>
          <div style={{ fontSize: '2rem', fontWeight: 700 }}>{dash?.openShifts ?? 0} / {dash?.unreadNotifications ?? 0}</div>
        </div>
      </div>

      <div className="toolbar">
        <Link className="btn btn-primary" to="/pos">Каса</Link>
        <Link className="btn btn-ghost" to="/receipts">Прихід</Link>
        <Link className="btn btn-ghost" to="/supplier-orders">Зам. постач.</Link>
        <Link className="btn btn-ghost" to="/reports-ext">Звіти+</Link>
        <Link className="btn btn-ghost" to="/periods">Періоди</Link>
        <Link className="btn btn-ghost" to="/mobile/inventory">Моб. інвент.</Link>
      </div>

      {dayClose && (
        <div className="card" style={{ marginBottom: '1rem' }}>
          <strong>Підсумки дня</strong>
          <div className="grid-2" style={{ marginTop: 8 }}>
            <div>Чеків: {dayClose.salesCount} · {money(dayClose.salesSum)}</div>
            <div>Готівка {money(dayClose.cash)} · Картка {money(dayClose.card)}</div>
            <div>Повернення: {dayClose.returnsCount} · {money(dayClose.returnsSum)}</div>
            <div>Зміни: відкриті {dayClose.openShifts} / закриті {dayClose.closedShifts}</div>
          </div>
        </div>
      )}

      {notifs.filter((n) => !n.isRead).length > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }}>
          <strong>Сповіщення</strong>
          <ul style={{ marginBottom: 0 }}>
            {notifs.filter((n) => !n.isRead).slice(0, 5).map((n) => (
              <li key={n.id}>
                {n.title}: {n.body}{' '}
                <button className="btn btn-ghost" type="button" onClick={async () => {
                  await api(`/api/notifications/${n.id}/read`, { method: 'POST' })
                  setNotifs(await api('/api/notifications'))
                }}>прочитано</button>
              </li>
            ))}
          </ul>
        </div>
      )}

      <div className="card">
        <h2 style={{ marginTop: 0, fontSize: '1.05rem' }}>Останні продажі</h2>
        {sales.length === 0 ? (
          <div className="empty">Поки немає реалізацій</div>
        ) : (
          <table>
            <thead>
              <tr>
                <th>Номер</th>
                <th>Дата</th>
                <th>Сума</th>
                <th>Фіскал</th>
              </tr>
            </thead>
            <tbody>
              {sales.map((d) => (
                <tr key={d.id}>
                  <td>{d.number}</td>
                  <td>{new Date(d.documentDate).toLocaleString('uk-UA')}</td>
                  <td>{money(d.totalAmount)}</td>
                  <td>{d.fiscalFiscalNumber || d.fiscalStatus || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  )
}
