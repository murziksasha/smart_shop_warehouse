import { useCallback, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, formatDate, money } from '../api/client'
import { DataTable, type DataColumn } from '../components/DataTable'
import { PageSkeleton } from '../components/Skeleton'
import { PageHeader } from '../components/PageHeader'
import { SimpleBarChart, SimpleLineChart } from '../components/SimpleChart'
import { useToast } from '../store/toast'

type DayRow = { day: string; checks: number; revenue: number; cost: number; profit: number; discount: number }
type ProdRow = { productId: string; productName: string; qty: number; revenue: number; cost: number; profit: number }
type AbcRow = { productName: string; revenue: number; sharePercent: number; class: string }

function defaultFrom() {
  const d = new Date()
  d.setDate(d.getDate() - 30)
  return d.toISOString().slice(0, 10)
}

function defaultTo() {
  return new Date().toISOString().slice(0, 10)
}

export function ReportsPage() {
  const toast = useToast()
  const [params] = useSearchParams()
  const [from, setFrom] = useState(defaultFrom)
  const [to, setTo] = useState(defaultTo)
  const [days, setDays] = useState<DayRow[]>([])
  const [products, setProducts] = useState<ProdRow[]>([])
  const [abc, setAbc] = useState<AbcRow[]>([])
  const [balances, setBalances] = useState<{ receivables: number; payables: number; items: unknown[] } | null>(
    null,
  )
  const [top, setTop] = useState<{ name: string; qty: number; amount: number }[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [tab, setTab] = useState<'days' | 'products' | 'abc' | 'top' | 'hours' | 'stock'>(() => {
    const t = params.get('tab')
    if (t === 'products' || t === 'abc' || t === 'top' || t === 'days' || t === 'hours' || t === 'stock')
      return t
    return 'days'
  })
  const [hours, setHours] = useState<{ hour: number; checks: number; revenue: number }[]>([])
  const [stockTypes, setStockTypes] = useState<{
    totalCost: number
    totalRetail: number
    items: { name: string; sku: number; qty: number; costValue: number; retailValue: number }[]
  } | null>(null)

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    const qs = `from=${from}&to=${to}`
    try {
      const [d, p, a, b, t, h, st] = await Promise.all([
        api<DayRow[]>(`/api/reports/sales-by-day?${qs}`),
        api<ProdRow[]>(`/api/reports/sales-by-product?${qs}`),
        api<AbcRow[]>(`/api/reports/abc?${qs}`),
        api<{ receivables: number; payables: number; items: unknown[] }>(
          '/api/reports/partner-balances',
        ).catch(() => null),
        api<{ name: string; qty: number; amount: number }[]>(`/api/reports/top-products?take=15&${qs}`).catch(
          () => [],
        ),
        api<{ hour: number; checks: number; revenue: number }[]>(`/api/reports/sales-by-hour?${qs}`).catch(
          () => [],
        ),
        api<{
          totalCost: number
          totalRetail: number
          items: { name: string; sku: number; qty: number; costValue: number; retailValue: number }[]
        }>('/api/reports/stock-by-type').catch(() => null),
      ])
      setDays(d)
      setProducts(p)
      setAbc(a)
      setBalances(b)
      setTop(t || [])
      setHours(h || [])
      setStockTypes(st)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    } finally {
      setLoading(false)
    }
  }, [from, to])

  useEffect(() => {
    void load()
  }, [load])

  const totalRev = days.reduce((s, d) => s + d.revenue, 0)
  const totalProfit = days.reduce((s, d) => s + d.profit, 0)
  const totalChecks = days.reduce((s, d) => s + d.checks, 0)

  const dayCols = useMemo<DataColumn<DayRow>[]>(
    () => [
      {
        id: 'day',
        label: 'День',
        sortValue: (d) => d.day,
        render: (d) => formatDate(d.day),
      },
      {
        id: 'checks',
        label: 'Чеків',
        align: 'right',
        sortValue: (d) => d.checks,
        render: (d) => d.checks,
      },
      {
        id: 'revenue',
        label: 'Виручка',
        align: 'right',
        sortValue: (d) => d.revenue,
        render: (d) => money(d.revenue),
      },
      {
        id: 'cost',
        label: 'Собів.',
        align: 'right',
        sortValue: (d) => d.cost,
        render: (d) => money(d.cost),
      },
      {
        id: 'profit',
        label: 'Прибуток',
        align: 'right',
        sortValue: (d) => d.profit,
        render: (d) => <strong>{money(d.profit)}</strong>,
      },
      {
        id: 'discount',
        label: 'Знижки',
        align: 'right',
        sortValue: (d) => d.discount,
        render: (d) => money(d.discount),
      },
    ],
    [],
  )

  const prodCols = useMemo<DataColumn<ProdRow>[]>(
    () => [
      {
        id: 'name',
        label: 'Товар',
        sortValue: (p) => p.productName,
        render: (p) => p.productName,
      },
      {
        id: 'qty',
        label: 'К-сть',
        align: 'right',
        sortValue: (p) => p.qty,
        render: (p) => p.qty,
      },
      {
        id: 'revenue',
        label: 'Виручка',
        align: 'right',
        sortValue: (p) => p.revenue,
        render: (p) => money(p.revenue),
      },
      {
        id: 'profit',
        label: 'Прибуток',
        align: 'right',
        sortValue: (p) => p.profit,
        render: (p) => money(p.profit),
      },
    ],
    [],
  )

  const abcCols = useMemo<DataColumn<AbcRow>[]>(
    () => [
      {
        id: 'class',
        label: 'Клас',
        sortValue: (r) => r.class,
        render: (r) => (
          <span className={`badge ${r.class === 'A' ? 'badge-ok' : 'badge-draft'}`}>{r.class}</span>
        ),
      },
      {
        id: 'name',
        label: 'Товар',
        sortValue: (r) => r.productName,
        render: (r) => r.productName,
      },
      {
        id: 'revenue',
        label: 'Виручка',
        align: 'right',
        sortValue: (r) => r.revenue,
        render: (r) => money(r.revenue),
      },
      {
        id: 'share',
        label: 'Частка %',
        align: 'right',
        sortValue: (r) => r.sharePercent,
        render: (r) => r.sharePercent,
      },
    ],
    [],
  )

  const topCols = useMemo<DataColumn<{ name: string; qty: number; amount: number }>[]>(
    () => [
      { id: 'name', label: 'Товар', sortValue: (r) => r.name, render: (r) => r.name },
      { id: 'qty', label: 'К-сть', align: 'right', sortValue: (r) => r.qty, render: (r) => r.qty },
      {
        id: 'amount',
        label: 'Сума',
        align: 'right',
        sortValue: (r) => r.amount,
        render: (r) => money(r.amount),
      },
    ],
    [],
  )

  function currentExportRows(): (string | number)[][] {
    if (tab === 'days') {
      return [
        ['day', 'checks', 'revenue', 'cost', 'profit', 'discount'],
        ...days.map((d) => [d.day, d.checks, d.revenue, d.cost, d.profit, d.discount]),
      ]
    }
    if (tab === 'hours') {
      return [
        ['hour', 'checks', 'revenue'],
        ...hours.map((h) => [h.hour, h.checks, h.revenue]),
      ]
    }
    if (tab === 'products') {
      return [
        ['product', 'qty', 'revenue', 'profit'],
        ...products.map((p) => [p.productName, p.qty, p.revenue, p.profit]),
      ]
    }
    if (tab === 'abc') {
      return [
        ['class', 'product', 'revenue', 'share'],
        ...abc.map((r) => [r.class, r.productName, r.revenue, r.sharePercent]),
      ]
    }
    return [
      ['product', 'qty', 'amount'],
      ...top.map((r) => [r.name, r.qty, r.amount]),
    ]
  }

  function exportCsv() {
    const rows = currentExportRows()
    const csv = rows.map((r) => r.join(';')).join('\n')
    const blob = new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8' })
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = `report-${tab}-${from}_${to}.csv`
    a.click()
    URL.revokeObjectURL(url)
    toast.success('CSV експортовано')
  }

  /** Wave 31: real .xlsx (minimal OOXML) + SpreadsheetML fallback */
  function exportExcel() {
    const rows = currentExportRows()
    void import('../lib/exportExcel').then(({ downloadXlsx }) => {
      downloadXlsx(`report-${tab}-${from}_${to}`, tab, rows)
      toast.success('Excel (.xlsx) експортовано')
    })
  }

  // Hooks must run before any conditional return (wave 39 lint fix)
  const chartDays = useMemo(
    () =>
      days.slice(-14).map((d) => ({
        label: formatDate(d.day).slice(0, 5),
        value: d.revenue,
      })),
    [days],
  )
  const chartTop = useMemo(
    () => top.slice(0, 10).map((t) => ({ label: t.name.slice(0, 10), value: t.amount })),
    [top],
  )
  const chartHours = useMemo(
    () =>
      hours
        .filter((h) => h.checks > 0 || h.revenue > 0)
        .map((h) => ({
          label: `${String(h.hour).padStart(2, '0')}`,
          value: h.revenue,
        })),
    [hours],
  )

  if (loading && days.length === 0) return <PageSkeleton rows={6} />

  return (
    <div data-testid="reports-page">
      <PageHeader
        title="Звіти"
        subtitle="Продажі, собівартість, прибуток, ABC · графіки без зовнішніх бібліотек"
        breadcrumbs={[{ label: 'Огляд', to: '/' }, { label: 'Звіти' }]}
      />
      {error && <div className="error-box">{error}</div>}

      <div className="toolbar">
        <label className="field" style={{ margin: 0 }}>
          <span className="muted" style={{ fontSize: '0.75rem' }}>
            З
          </span>
          <input type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
        </label>
        <label className="field" style={{ margin: 0 }}>
          <span className="muted" style={{ fontSize: '0.75rem' }}>
            По
          </span>
          <input type="date" value={to} onChange={(e) => setTo(e.target.value)} />
        </label>
        <div className="filter-chips" data-testid="report-period-presets">
          {(
            [
              ['today', 'Сьогодні'],
              ['week', '7 днів'],
              ['month', '30 днів'],
              ['year', 'Рік'],
            ] as const
          ).map(([id, label]) => (
            <button
              key={id}
              type="button"
              className="chip"
              onClick={() => {
                const end = new Date()
                const start = new Date()
                if (id === 'today') {
                  /* same day */
                } else if (id === 'week') start.setDate(start.getDate() - 7)
                else if (id === 'month') start.setDate(start.getDate() - 30)
                else start.setFullYear(start.getFullYear() - 1)
                setFrom(start.toISOString().slice(0, 10))
                setTo(end.toISOString().slice(0, 10))
              }}
            >
              {label}
            </button>
          ))}
        </div>
        <button className="btn btn-primary" type="button" onClick={() => void load()} disabled={loading}>
          {loading ? '…' : 'Оновити'}
        </button>
        <button className="btn btn-ghost" type="button" onClick={exportCsv} data-testid="report-export-csv">
          CSV
        </button>
        <button className="btn btn-ghost" type="button" onClick={exportExcel} data-testid="report-export-excel">
          Excel
        </button>
      </div>

      <div className="grid-2" style={{ marginBottom: '1.25rem' }}>
        <div className="card">
          <div className="muted">Виручка</div>
          <div className="money" style={{ fontSize: '1.8rem', fontWeight: 700 }}>
            {money(totalRev)}
          </div>
          <div className="muted">{totalChecks} чеків</div>
        </div>
        <div className="card">
          <div className="muted">Прибуток</div>
          <div className="money" style={{ fontSize: '1.8rem', fontWeight: 700 }}>
            {money(totalProfit)}
          </div>
        </div>
        <div className="card">
          <div className="muted">Дебіторка</div>
          <div className="money" style={{ fontSize: '1.8rem', fontWeight: 700 }}>
            {money(balances?.receivables || 0)}
          </div>
        </div>
        <div className="card">
          <div className="muted">Кредиторка</div>
          <div className="money" style={{ fontSize: '1.8rem', fontWeight: 700 }}>
            {money(balances?.payables || 0)}
          </div>
        </div>
      </div>

      {chartDays.length > 1 && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="report-chart">
          <SimpleLineChart data={chartDays} title="Виручка по днях" valueFormat={(n) => money(n)} />
        </div>
      )}
      {tab === 'top' && chartTop.length > 0 && (
        <div className="card" style={{ marginBottom: '1rem' }}>
          <SimpleBarChart data={chartTop} title="Топ товарів" valueFormat={(n) => money(n)} />
        </div>
      )}
      {(tab === 'hours' || chartHours.length > 0) && tab === 'hours' && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="report-hours-chart">
          <SimpleBarChart data={chartHours} title="Виручка по годинах" valueFormat={(n) => money(n)} />
        </div>
      )}

      <div className="toolbar">
        {(
          [
            ['days', 'По днях'],
            ['hours', 'По годинах'],
            ['products', 'По товарах'],
            ['abc', 'ABC'],
            ['top', 'Топ'],
            ['stock', 'Склад/види'],
          ] as const
        ).map(([id, label]) => (
          <button
            key={id}
            type="button"
            className={`btn ${tab === id ? 'btn-primary' : 'btn-ghost'}`}
            data-testid={
              id === 'hours' ? 'report-tab-hours' : id === 'stock' ? 'report-tab-stock' : undefined
            }
            onClick={() => setTab(id)}
          >
            {label}
          </button>
        ))}
      </div>

      {tab === 'days' && (
        <DataTable
          rows={days}
          rowKey={(d) => d.day}
          storageKey="report-days"
          loading={loading}
          emptyText="Немає продажів за період"
          columns={dayCols}
          maxHeight="min(55vh, 520px)"
          pageSize={30}
        />
      )}
      {tab === 'hours' && (
        <DataTable
          rows={hours}
          rowKey={(h) => String(h.hour)}
          storageKey="report-hours"
          loading={loading}
          emptyText="Немає продажів за період"
          columns={[
            {
              id: 'hour',
              label: 'Година (UTC)',
              sortValue: (h) => h.hour,
              render: (h) => `${String(h.hour).padStart(2, '0')}:00`,
            },
            {
              id: 'checks',
              label: 'Чеків',
              align: 'right' as const,
              sortValue: (h) => h.checks,
              render: (h) => h.checks,
            },
            {
              id: 'revenue',
              label: 'Виручка',
              align: 'right' as const,
              sortValue: (h) => h.revenue,
              render: (h) => money(h.revenue),
            },
          ]}
          maxHeight="min(55vh, 520px)"
          pageSize={24}
        />
      )}
      {tab === 'products' && (
        <DataTable
          rows={products}
          rowKey={(p) => p.productId}
          storageKey="report-products"
          loading={loading}
          emptyText="Немає даних"
          columns={prodCols}
          maxHeight="min(55vh, 520px)"
        />
      )}
      {tab === 'abc' && (
        <DataTable
          rows={abc}
          rowKey={(r) => `${r.class}-${r.productName}-${r.revenue}`}
          storageKey="report-abc"
          loading={loading}
          emptyText="Немає даних"
          columns={abcCols}
          maxHeight="min(55vh, 520px)"
        />
      )}
      {tab === 'top' && (
        <DataTable
          rows={top}
          rowKey={(r) => `${r.name}-${r.qty}-${r.amount}`}
          storageKey="report-top"
          loading={loading}
          emptyText="Немає даних"
          columns={topCols}
          maxHeight="min(55vh, 520px)"
        />
      )}
      {tab === 'stock' && (
        <div data-testid="report-stock-by-type">
          {stockTypes && (
            <p className="muted" style={{ marginBottom: 8 }}>
              Собів. {money(stockTypes.totalCost)} · Роздріб {money(stockTypes.totalRetail)}
            </p>
          )}
          <DataTable
            rows={stockTypes?.items || []}
            rowKey={(r) => r.name}
            storageKey="report-stock-type"
            loading={loading}
            emptyText="Немає залишків"
            columns={[
              {
                id: 'name',
                label: 'Вид',
                sortValue: (r) => r.name,
                render: (r) => r.name,
              },
              {
                id: 'sku',
                label: 'SKU',
                align: 'right' as const,
                sortValue: (r) => r.sku,
                render: (r) => r.sku,
              },
              {
                id: 'qty',
                label: 'К-сть',
                align: 'right' as const,
                sortValue: (r) => r.qty,
                render: (r) => r.qty,
              },
              {
                id: 'cost',
                label: 'Собів.',
                align: 'right' as const,
                sortValue: (r) => r.costValue,
                render: (r) => money(r.costValue),
              },
              {
                id: 'retail',
                label: 'Роздріб',
                align: 'right' as const,
                sortValue: (r) => r.retailValue,
                render: (r) => money(r.retailValue),
              },
            ]}
            maxHeight="min(55vh, 520px)"
          />
        </div>
      )}
    </div>
  )
}
