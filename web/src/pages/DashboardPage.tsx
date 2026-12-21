import { useEffect, useState } from 'react'
import { Link, Navigate } from 'react-router-dom'
import { api, type Doc, DocumentType, money } from '../api/client'
import { useAuth } from '../store/auth'
import { DayWizard } from '../components/DayWizard'
import { PageSkeleton } from '../components/Skeleton'
import { PageHeader } from '../components/PageHeader'
import { StatCard } from '../components/StatCard'
import { Sparkline } from '../components/Sparkline'
import { EmptyState } from '../components/EmptyState'
import { AttentionList } from '../components/AttentionList'
import { IconCash, IconDoc, IconPackage } from '../components/Icons'

type DayRow = { day: string; checks: number; revenue: number }

export function DashboardPage() {
  const { user, hasPermission } = useAuth()
  const [dash, setDash] = useState<any>(null)
  const [sales, setSales] = useState<Doc[]>([])
  const [notifs, setNotifs] = useState<any[]>([])
  const [dayClose, setDayClose] = useState<any>(null)
  const [health, setHealth] = useState('…')
  const [loading, setLoading] = useState(true)
  const [period, setPeriod] = useState<'today' | 'week'>('today')
  const [spark, setSpark] = useState<number[]>([])
  const [lowDigest, setLowDigest] = useState<{
    count: number
    items: { product?: string; qty?: number; minQty?: number; barcode?: string }[]
  } | null>(null)
  const [topToday, setTopToday] = useState<{
    items: { name: string; qty: number; amount: number; barcode?: string }[]
  } | null>(null)
  const [marginToday, setMarginToday] = useState<{
    revenue: number
    cost: number
    profit: number
    marginPercent: number
    checks: number
  } | null>(null)
  const [deadStock, setDeadStock] = useState<{
    days: number
    count: number
    items: { name: string; qty: number; stockValue: number }[]
  } | null>(null)
  const [opsSnap, setOpsSnap] = useState<{
    drafts: number
    openShifts: number
    salesToday: number
    offlinePending: number
    offlineFailed: number
    held: number
  } | null>(null)
  const [stockByType, setStockByType] = useState<{
    totalCost: number
    totalRetail: number
    items: { name: string; sku: number; costValue: number; retailValue: number }[]
  } | null>(null)
  const [salesWow, setSalesWow] = useState<{
    current: { checks: number; revenue: number }
    previous: { checks: number; revenue: number }
    revenueDeltaPercent: number
    checksDelta: number
  } | null>(null)
  const [supplierPay, setSupplierPay] = useState<{
    totalPayable: number
    items: { name: string; payable: number }[]
  } | null>(null)
  const [periodBanner, setPeriodBanner] = useState<string | null>(null)

  const isCashier =
    user?.roleCode === 'cashier' ||
    (user?.permissions?.includes('pos.use') && !user?.permissions?.includes('settings.manage'))

  useEffect(() => {
    if (user?.roleCode === 'cashier') return
    setLoading(true)
    const from = new Date()
    from.setDate(from.getDate() - 7)
    const qs = `from=${from.toISOString().slice(0, 10)}&to=${new Date().toISOString().slice(0, 10)}`
    const canReports = hasPermission('reports.view')
    const canDocs = hasPermission(['documents.view', 'pos.use'])
    const canWarehouse = hasPermission(['warehouse.view', 'documents.view', 'pos.use'])
    const canDash = hasPermission(['reports.view', 'settings.manage', 'documents.view'])

    Promise.all([
      api<{ status: string; version?: string }>('/api/health')
        .then((h) => setHealth(`${h.status}${h.version ? ' · ' + h.version : ''}`))
        .catch(() => setHealth('error')),
      canDash
        ? Promise.all([
            api('/api/dashboard').catch(() => null),
            api<{ draftDocuments?: number; failedFiscal?: number; openShifts?: number; lowStockCount?: number }>(
              '/api/ops/attention',
            ).catch(() => null),
          ]).then(([d, ops]) => {
            setDash({
              ...(d || {}),
              draftDocuments: ops?.draftDocuments,
              failedFiscal: ops?.failedFiscal,
              openShifts: ops?.openShifts ?? (d as { openShifts?: number } | null)?.openShifts,
              lowStockCount: ops?.lowStockCount ?? (d as { lowStockCount?: number } | null)?.lowStockCount,
            })
          })
        : Promise.resolve(),
      canDocs
        ? api<Doc[]>(`/api/documents?type=${DocumentType.Sale}&take=5`).then(setSales).catch(() => setSales([]))
        : Promise.resolve(),
      api<any[]>('/api/notifications').then(setNotifs).catch(() => setNotifs([])),
      canReports ? api('/api/reports/day-close').then(setDayClose).catch(() => setDayClose(null)) : Promise.resolve(),
      canReports || hasPermission('pos.use')
        ? api<DayRow[]>(`/api/reports/sales-by-day?${qs}`)
            .then((d) => setSpark(d.map((x) => x.revenue)))
            .catch(() => setSpark([]))
        : Promise.resolve(),
      canWarehouse
        ? api<{ count: number; items: { product?: string; qty?: number; minQty?: number; barcode?: string }[] }>(
            '/api/warehouse/low-stock/digest?take=6',
          )
            .then(setLowDigest)
            .catch(() => setLowDigest(null))
        : Promise.resolve(),
      canReports || hasPermission('pos.use')
        ? api<{ items: { name: string; qty: number; amount: number; barcode?: string }[] }>(
            '/api/reports/top-products-today?take=6',
          )
            .then(setTopToday)
            .catch(() => setTopToday(null))
        : Promise.resolve(),
      canReports
        ? api<{
            revenue: number
            cost: number
            profit: number
            marginPercent: number
            checks: number
          }>('/api/reports/margin-today')
            .then(setMarginToday)
            .catch(() => setMarginToday(null))
        : Promise.resolve(),
      canReports
        ? api<{ days: number; count: number; items: { name: string; qty: number; stockValue: number }[] }>(
            '/api/reports/dead-stock?days=30&take=6',
          )
            .then(setDeadStock)
            .catch(() => setDeadStock(null))
        : Promise.resolve(),
      canDash
        ? api<{
            drafts: number
            openShifts: number
            salesToday: number
            offlinePending: number
            offlineFailed: number
            held: number
          }>('/api/ops/snapshot')
            .then(setOpsSnap)
            .catch(() => setOpsSnap(null))
        : Promise.resolve(),
      canReports || hasPermission('warehouse.view')
        ? api<{
            totalCost: number
            totalRetail: number
            items: { name: string; sku: number; costValue: number; retailValue: number }[]
          }>('/api/reports/stock-by-type')
            .then(setStockByType)
            .catch(() => setStockByType(null))
        : Promise.resolve(),
      canReports || hasPermission('pos.use')
        ? api<{
            current: { checks: number; revenue: number }
            previous: { checks: number; revenue: number }
            revenueDeltaPercent: number
            checksDelta: number
          }>('/api/reports/sales-wow')
            .then(setSalesWow)
            .catch(() => setSalesWow(null))
        : Promise.resolve(),
      hasPermission(['finance.view', 'reports.view', 'partners.view'])
        ? api<{ totalPayable: number; items: { name: string; payable: number }[] }>(
            '/api/reports/supplier-payables?take=6',
          )
            .then(setSupplierPay)
            .catch(() => setSupplierPay(null))
        : Promise.resolve(),
      api<{ lockedToday: boolean; message: string }>('/api/periods/status')
        .then((p) => setPeriodBanner(p.lockedToday ? p.message : p.message))
        .catch(() => setPeriodBanner(null)),
    ]).finally(() => setLoading(false))
  }, [user?.roleCode, hasPermission])

  if (user?.roleCode === 'cashier') {
    return <Navigate to="/pos" replace />
  }

  if (loading && !dash) {
    return <PageSkeleton rows={4} />
  }

  return (
    <div data-testid="dashboard-page">
      <PageHeader
        title="Огляд"
        subtitle={
          <>
            {user?.displayName} · <span className="badge badge-ok">{health}</span>
            {isCashier ? ' · роль каса' : ''} · Ctrl+K
          </>
        }
        actions={
          <div className="filter-chips" data-testid="dash-period">
            <button
              type="button"
              className={`chip${period === 'today' ? ' active' : ''}`}
              onClick={() => setPeriod('today')}
            >
              Сьогодні
            </button>
            <button
              type="button"
              className={`chip${period === 'week' ? ' active' : ''}`}
              onClick={() => setPeriod('week')}
            >
              7 днів
            </button>
          </div>
        }
      />

      <DayWizard />

      {periodBanner && (
        <div
          className="card"
          style={{ marginBottom: '1rem', fontSize: '0.9rem' }}
          data-testid="period-status-banner"
        >
          <strong>Період:</strong> <span className="muted">{periodBanner}</span>
        </div>
      )}

      {salesWow && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="sales-wow">
          <strong>Тиждень vs попередній</strong>
          <div className="grid-2" style={{ gap: 8, marginTop: 8, fontSize: '0.9rem' }}>
            <div>
              Зараз: <strong className="money">{money(salesWow.current.revenue)}</strong>
              <span className="muted"> · {salesWow.current.checks} чек.</span>
            </div>
            <div>
              Минулий: <span className="money">{money(salesWow.previous.revenue)}</span>
              <span className="muted"> · {salesWow.previous.checks} чек.</span>
            </div>
          </div>
          <div style={{ marginTop: 6 }}>
            <span
              style={{
                color: salesWow.revenueDeltaPercent >= 0 ? 'var(--success)' : 'var(--danger)',
                fontWeight: 700,
              }}
            >
              {salesWow.revenueDeltaPercent >= 0 ? '↑' : '↓'}
              {Math.abs(salesWow.revenueDeltaPercent)}% виручка
            </span>
            <span className="muted"> · Δ чеків {salesWow.checksDelta >= 0 ? '+' : ''}{salesWow.checksDelta}</span>
          </div>
        </div>
      )}

      {opsSnap && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="ops-snapshot">
          <strong>Операції зараз</strong>
          <div className="toolbar" style={{ marginTop: 8, flexWrap: 'wrap', gap: 8, fontSize: '0.9rem' }}>
            <Link to="/documents?status=0">Чернетки: {opsSnap.drafts}</Link>
            <span className="muted">·</span>
            <span>Зміни: {opsSnap.openShifts}</span>
            <span className="muted">·</span>
            <span>Чеки сьогодні: {opsSnap.salesToday}</span>
            <span className="muted">·</span>
            <span>Відкладені: {opsSnap.held}</span>
            {(opsSnap.offlinePending > 0 || opsSnap.offlineFailed > 0) && (
              <>
                <span className="muted">·</span>
                <span data-testid="ops-offline">
                  Offline {opsSnap.offlinePending}/{opsSnap.offlineFailed}
                </span>
              </>
            )}
          </div>
        </div>
      )}

      {/* Wave 42: quick actions */}
      <div className="toolbar" data-testid="dash-quick-actions" style={{ marginBottom: '1rem', flexWrap: 'wrap' }}>
        {hasPermission('pos.use') && (
          <>
            <Link className="btn btn-primary" to="/pos">
              Каса
            </Link>
            <Link className="btn btn-ghost" to="/pos?close=1">
              Z / Закрити
            </Link>
          </>
        )}
        {hasPermission('documents.post') && (
          <Link className="btn btn-ghost" to="/receipts">
            Прихід
          </Link>
        )}
        {hasPermission('warehouse.view') && (
          <Link className="btn btn-ghost" to="/warehouse?low=1">
            Низькі залишки
          </Link>
        )}
        {hasPermission('documents.view') && (
          <Link className="btn btn-ghost" to="/documents?status=0">
            Чернетки
          </Link>
        )}
        <Link className="btn btn-ghost" to="/inbox">
          Сповіщення
        </Link>
        {hasPermission('reports.view') && (
          <Link className="btn btn-ghost" to="/reports?tab=hours">
            По годинах
          </Link>
        )}
        {hasPermission('partners.view') && (
          <Link className="btn btn-ghost" to="/partners">
            Партнери
          </Link>
        )}
      </div>

      <div className="grid-4" style={{ marginBottom: '1.25rem' }}>
        <StatCard
          label={period === 'today' ? 'Продажі сьогодні' : 'Продажі (орієнтир)'}
          value={money(dash?.salesTodaySum || 0)}
          hint={
            <>
              {dash?.salesTodayCount || 0} чеків
              {dash?.salesYesterdaySum != null && (
                <>
                  {' '}
                  · вчора {money(dash.salesYesterdaySum)}
                  {dash.salesDeltaPercent != null && (
                    <span
                      style={{
                        color:
                          dash.salesDeltaPercent >= 0 ? 'var(--success)' : 'var(--danger)',
                        marginLeft: 4,
                      }}
                    >
                      {dash.salesDeltaPercent >= 0 ? '↑' : '↓'}
                      {Math.abs(dash.salesDeltaPercent)}%
                    </span>
                  )}
                </>
              )}
            </>
          }
          to="/reports?tab=days"
          tone="success"
          sparkline={spark.length > 1 ? <Sparkline values={spark} /> : undefined}
          testId="kpi-sales"
        />
        <StatCard
          label="Склад (собів.)"
          value={money(dash?.stockValue || 0)}
          hint={`${dash?.skuWithStock || 0} позицій`}
          to="/warehouse"
          testId="kpi-stock"
        />
        <StatCard
          label="Низькі залишки"
          value={dash?.lowStockCount ?? '—'}
          hint="Фільтр LOW на складі"
          to="/warehouse?low=1"
          tone={(dash?.lowStockCount ?? 0) > 0 ? 'warning' : 'default'}
          testId="kpi-low"
        />
        <StatCard
          label="Зміни / сповіщення"
          value={`${dash?.openShifts ?? 0} / ${dash?.unreadNotifications ?? 0}`}
          hint="Каса та inbox"
          to="/inbox"
          tone={(dash?.openShifts ?? 0) > 0 ? 'warning' : 'default'}
          testId="kpi-shifts"
        />
      </div>

      <div style={{ marginBottom: '1rem' }}>
        <AttentionList dash={dash} />
      </div>

      {lowDigest && lowDigest.count > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="low-stock-digest">
          <div className="toolbar" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
            <strong>Низькі залишки · {lowDigest.count}</strong>
            <Link className="btn btn-ghost" to="/warehouse?low=1">
              Усі LOW →
            </Link>
          </div>
          <ul style={{ margin: 0, paddingLeft: '1.1rem' }}>
            {lowDigest.items.map((it, i) => (
              <li key={i} className="muted" style={{ marginBottom: 4 }}>
                <strong style={{ color: 'var(--text)' }}>{it.product || '—'}</strong>
                {' · '}
                {it.qty ?? 0} / мін {it.minQty ?? '—'}
                {it.barcode ? ` · ${it.barcode}` : ''}
              </li>
            ))}
          </ul>
        </div>
      )}

      {marginToday && marginToday.checks > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="margin-today">
          <div className="toolbar" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
            <strong>Маржа сьогодні</strong>
            <span className="badge badge-ok">{marginToday.marginPercent}%</span>
          </div>
          <div className="grid-2" style={{ gap: 8, fontSize: '0.9rem' }}>
            <div>
              Виручка: <strong className="money">{money(marginToday.revenue)}</strong>
            </div>
            <div>
              Собів.: <span className="money">{money(marginToday.cost)}</span>
            </div>
            <div>
              Прибуток: <strong className="money">{money(marginToday.profit)}</strong>
            </div>
            <div className="muted">Чеків: {marginToday.checks}</div>
          </div>
        </div>
      )}

      {topToday && topToday.items.length > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="top-products-today">
          <div className="toolbar" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
            <strong>Топ продажів сьогодні</strong>
            <Link className="btn btn-ghost" to="/reports">
              Звіти →
            </Link>
          </div>
          <ol style={{ margin: 0, paddingLeft: '1.2rem' }}>
            {topToday.items.map((it, i) => (
              <li key={i} style={{ marginBottom: 4 }}>
                <strong>{it.name}</strong>
                <span className="muted">
                  {' '}
                  · {it.qty} · {money(it.amount)}
                </span>
              </li>
            ))}
          </ol>
        </div>
      )}

      {deadStock && deadStock.count > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="dead-stock">
          <div className="toolbar" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
            <strong>Без продажів {deadStock.days} дн. · {deadStock.count}</strong>
            <Link className="btn btn-ghost" to="/warehouse">
              Склад →
            </Link>
          </div>
          <ul style={{ margin: 0, paddingLeft: '1.1rem' }}>
            {deadStock.items.map((it, i) => (
              <li key={i} className="muted" style={{ marginBottom: 4 }}>
                <strong style={{ color: 'var(--text)' }}>{it.name}</strong>
                {' · '}
                {it.qty} · {money(it.stockValue)}
              </li>
            ))}
          </ul>
        </div>
      )}

      {stockByType && stockByType.items.length > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="stock-by-type">
          <div className="toolbar" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
            <strong>Склад за видами</strong>
            <span className="muted money">
              {money(stockByType.totalCost)} / {money(stockByType.totalRetail)}
            </span>
          </div>
          <ul style={{ margin: 0, paddingLeft: '1.1rem' }}>
            {stockByType.items.slice(0, 8).map((it, i) => (
              <li key={i} style={{ marginBottom: 4 }}>
                <strong>{it.name}</strong>
                <span className="muted">
                  {' '}
                  · {it.sku} SKU · {money(it.costValue)}
                </span>
              </li>
            ))}
          </ul>
        </div>
      )}

      {supplierPay && supplierPay.items.length > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="supplier-payables">
          <div className="toolbar" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
            <strong>Борг постачальникам</strong>
            <span className="money">{money(supplierPay.totalPayable)}</span>
          </div>
          <ul style={{ margin: 0, paddingLeft: '1.1rem' }}>
            {supplierPay.items.map((it, i) => (
              <li key={i} className="muted" style={{ marginBottom: 4 }}>
                <strong style={{ color: 'var(--text)' }}>{it.name}</strong>
                {' · '}
                <span className="money">{money(it.payable)}</span>
              </li>
            ))}
          </ul>
        </div>
      )}

      {Array.isArray(dash?.salesByStore) && dash.salesByStore.length > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="store-compare">
          <strong>Порівняння точок / складів (сьогодні)</strong>
          <table style={{ marginTop: 8 }}>
            <thead>
              <tr>
                <th>Склад</th>
                <th>Центр</th>
                <th className="money">Чеків</th>
                <th className="money">Виручка</th>
                <th className="money">Прибуток</th>
              </tr>
            </thead>
            <tbody>
              {dash.salesByStore.map(
                (s: {
                  warehouseId: string
                  warehouseName: string
                  accountingCenterName?: string
                  checks: number
                  revenue: number
                  profit: number
                }) => (
                  <tr key={s.warehouseId}>
                    <td>{s.warehouseName}</td>
                    <td className="muted">{s.accountingCenterName || '—'}</td>
                    <td className="money">{s.checks}</td>
                    <td className="money">{money(s.revenue)}</td>
                    <td className="money">{money(s.profit)}</td>
                  </tr>
                ),
              )}
            </tbody>
          </table>
          <Link className="btn btn-ghost" to="/reports" style={{ marginTop: 8 }}>
            Детальні звіти →
          </Link>
        </div>
      )}

      <div className="toolbar">
        <Link className="btn btn-primary" to="/pos">
          <IconCash size={16} /> Каса
        </Link>
        <Link className="btn btn-ghost" to="/receipts">
          <IconDoc size={16} /> Прихід
        </Link>
        <Link className="btn btn-ghost" to="/products">
          <IconPackage size={16} /> Товари
        </Link>
        <Link className="btn btn-ghost" to="/partners">
          Партнери
        </Link>
        <Link className="btn btn-ghost" to="/warehouse">
          Склад
        </Link>
        <Link className="btn btn-ghost" to="/reports">
          Звіти
        </Link>
        <Link className="btn btn-ghost" to="/supplier-orders">
          Зам. постач.
        </Link>
        <Link className="btn btn-ghost" to="/mobile/inventory">
          Моб. інвент.
        </Link>
      </div>

      {dayClose && (
        <div className="card" style={{ marginBottom: '1rem' }}>
          <strong>Підсумки дня</strong>
          <div className="grid-2" style={{ marginTop: 8 }}>
            <div>
              Чеків: {dayClose.salesCount} · <span className="money">{money(dayClose.salesSum)}</span>
            </div>
            <div>
              Готівка <span className="money">{money(dayClose.cash)}</span> · Картка{' '}
              <span className="money">{money(dayClose.card)}</span>
            </div>
            <div>
              Повернення: {dayClose.returnsCount} ·{' '}
              <span className="money">{money(dayClose.returnsSum)}</span>
            </div>
            <div>
              Зміни: відкриті {dayClose.openShifts} / закриті {dayClose.closedShifts}
            </div>
          </div>
        </div>
      )}

      {notifs.filter((n) => !n.isRead).length > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }}>
          <strong>Сповіщення</strong>
          <ul style={{ marginBottom: 0 }}>
            {notifs
              .filter((n) => !n.isRead)
              .slice(0, 5)
              .map((n) => (
                <li key={n.id}>
                  {n.title}: {n.body}{' '}
                  <button
                    className="btn btn-ghost"
                    type="button"
                    onClick={async () => {
                      await api(`/api/notifications/${n.id}/read`, { method: 'POST' })
                      setNotifs(await api('/api/notifications'))
                    }}
                  >
                    прочитано
                  </button>
                </li>
              ))}
          </ul>
        </div>
      )}

      <div className="card">
        <h2 style={{ marginTop: 0, fontSize: '1.05rem' }}>Останні продажі</h2>
        {sales.length === 0 ? (
          <EmptyState
            title="Поки немає реалізацій"
            description="Відкрийте касу і проведіть перший чек"
            action={
              <Link className="btn btn-primary" to="/pos">
                Відкрити касу
              </Link>
            }
          />
        ) : (
          <table>
            <thead>
              <tr>
                <th>Номер</th>
                <th>Дата</th>
                <th className="money">Сума</th>
                <th>Фіскал</th>
              </tr>
            </thead>
            <tbody>
              {sales.map((d) => (
                <tr key={d.id}>
                  <td>{d.number}</td>
                  <td>{new Date(d.documentDate).toLocaleString('uk-UA')}</td>
                  <td className="money">{money(d.totalAmount)}</td>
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
