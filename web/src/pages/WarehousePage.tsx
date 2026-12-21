import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import {
  api,
  downloadAuthed,
  formatDateTime,
  money,
  type StockRow,
  type MovementRow,
  type Warehouse,
  DocTypeLabel,
} from '../api/client'
import { DataTable, type DataColumn } from '../components/DataTable'
import { InlineEditCell } from '../components/InlineEditCell'
import { useDebounce } from '../hooks/useDebounce'
import { joinWarehouse, setRealtimeHandlers, startRealtime } from '../realtime/hub'
import { useToast } from '../store/toast'
import { useAuth } from '../store/auth'
import { PageHeader } from '../components/PageHeader'
import { ErrorPanel } from '../components/ErrorPanel'



const kindLabel: Record<number, string> = {
  1: 'Прихід',
  2: 'Витрата',
  3: 'Коригування',
  4: 'Резерв',
  5: 'Зняття резерву',
}

export function WarehousePage() {
  const toast = useToast()
  const canEditLimits = useAuth((s) => s.hasPermission('documents.post'))
  const [params] = useSearchParams()
  const [tab, setTab] = useState<'stock' | 'movements' | 'low' | 'compare'>(() =>
    params.get('low') === '1' ? 'low' : params.get('compare') === '1' ? 'compare' : 'stock',
  )
  const [compare, setCompare] = useState<{
    warehouses: { id: string; name: string }[]
    items: {
      productId: string
      name: string
      article?: string
      anyLow: boolean
      cells: { warehouseId: string; warehouseName: string; qty: number; isLow: boolean }[]
    }[]
    total: number
  } | null>(null)
  const [compareQ, setCompareQ] = useState('')
  const [ordering, setOrdering] = useState(false)
  const [rows, setRows] = useState<StockRow[]>([])
  const [moves, setMoves] = useState<MovementRow[]>([])
  const [low, setLow] = useState<
    { productId: string; product: string; qty: number; minQty: number; maxQty: number; suggestedOrder: number }[]
  >([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [q, setQ] = useState('')
  const debouncedQ = useDebounce(q, 350)
  const [onlyLow, setOnlyLow] = useState(() => params.get('low') === '1')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [liveFlash, setLiveFlash] = useState<string | null>(null)
  const [liveAt, setLiveAt] = useState<string | null>(null)

  useEffect(() => {
    api<Warehouse[]>('/api/warehouse/warehouses')
      .then((w) => {
        setWarehouses(w)
        if (w[0]) setWarehouseId(w[0].id)
      })
      .catch(() => {})
  }, [])

  // Wave 26: deep-link ?low=1
  useEffect(() => {
    if (params.get('low') === '1') {
      setOnlyLow(true)
      setTab('low')
    }
  }, [params])

  const loadStock = useCallback(
    async (search = debouncedQ) => {
      setLoading(true)
      setError('')
      try {
        const qs = new URLSearchParams()
        if (search) qs.set('q', search)
        if (warehouseId) qs.set('warehouseId', warehouseId)
        setRows(await api<StockRow[]>(`/api/warehouse/stock?${qs}`))
      } catch (e) {
        setError(e instanceof Error ? e.message : 'Помилка')
      } finally {
        setLoading(false)
      }
    },
    [debouncedQ, warehouseId],
  )

  const loadMoves = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const qs = warehouseId ? `?warehouseId=${warehouseId}&take=200` : '?take=200'
      setMoves(await api<MovementRow[]>(`/api/warehouse/movements${qs}`))
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    } finally {
      setLoading(false)
    }
  }, [warehouseId])

  const loadLow = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const qs = warehouseId ? `?warehouseId=${warehouseId}` : ''
      setLow(await api(`/api/stock-limits/low${qs}`))
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    } finally {
      setLoading(false)
    }
  }, [warehouseId])

  const loadCompare = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const qs = new URLSearchParams({ take: '50', skip: '0' })
      if (compareQ) qs.set('q', compareQ)
      setCompare(await api(`/api/warehouse/stock/compare?${qs}`))
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    } finally {
      setLoading(false)
    }
  }, [compareQ])

  async function orderFromLow() {
    if (!warehouseId) {
      toast.error('Оберіть склад')
      return
    }
    setOrdering(true)
    try {
      const res = await api<{ number: string; lines: number }>('/api/supplier-orders/from-low-stock', {
        method: 'POST',
        body: JSON.stringify({ warehouseId, comment: 'з UI LOW' }),
      })
      toast.success(`Замовлення ${res.number}`, `${res.lines} позицій`)
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Помилка')
    } finally {
      setOrdering(false)
    }
  }

  async function transferFromCompare(productId: string, fromId: string, toId: string, qty: number) {
    try {
      const res = await api<{ number: string }>('/api/warehouse/transfer-request', {
        method: 'POST',
        body: JSON.stringify({
          fromWarehouseId: fromId,
          toWarehouseId: toId,
          comment: 'з порівняння',
          lines: [{ productId, quantity: qty, price: 0, purchasePrice: 0 }],
        }),
      })
      toast.success(`Переміщення ${res.number}`)
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Помилка')
    }
  }

  useEffect(() => {
    if (tab === 'stock') void loadStock()
    else if (tab === 'movements') void loadMoves()
    else if (tab === 'compare') void loadCompare()
    else void loadLow()
  }, [tab, loadStock, loadMoves, loadLow, loadCompare])

  useEffect(() => {
    setRealtimeHandlers({
      onStockChanged: (p) => {
        const match =
          !warehouseId || p.warehouseId === warehouseId || p.targetWarehouseId === warehouseId
        if (!match) return
        setLiveFlash(p.message)
        setLiveAt(p.at)
        if (tab === 'stock') void loadStock()
        else if (tab === 'movements') void loadMoves()
        else void loadLow()
        toast.info('Склад оновлено', p.message)
      },
    })
    void startRealtime().then(() => {
      if (warehouseId) void joinWarehouse(warehouseId)
    })
  }, [warehouseId, tab, loadStock, loadMoves, loadLow, toast])

  async function patchLimit(productId: string, body: { minQty?: number; maxQty?: number }) {
    if (!warehouseId) throw new Error('Оберіть склад')
    await api('/api/stock-limits', {
      method: 'PATCH',
      body: JSON.stringify({ warehouseId, productId, ...body }),
    })
    // refresh min on row
    setRows((prev) =>
      prev.map((r) => {
        if (r.productId !== productId) return r
        const minQty = body.minQty !== undefined ? body.minQty : r.minQty
        const maxQty = body.maxQty !== undefined ? body.maxQty : r.maxQty
        const isLowStock = minQty != null && r.quantity <= minQty
        return { ...r, minQty, maxQty, isLowStock }
      }),
    )
  }

  const displayRows = useMemo(
    () => (onlyLow ? rows.filter((r) => r.isLowStock) : rows),
    [rows, onlyLow],
  )

  const totals = useMemo(() => {
    const qty = displayRows.reduce((s, r) => s + (r.quantity || 0), 0)
    const value = displayRows.reduce((s, r) => s + (r.stockValue || 0), 0)
    const lowCount = rows.filter((r) => r.isLowStock).length
    return { qty, value, skus: displayRows.length, lowCount }
  }, [displayRows, rows])

  const stockCols = useMemo<DataColumn<StockRow>[]>(
    () => [
      {
        id: 'name',
        label: 'Товар',
        sortValue: (r) => r.productName,
        render: (r) => (
          <div>
            <div>
              {r.isLowStock && (
                <span className="badge badge-draft" style={{ marginRight: 6 }}>
                  LOW
                </span>
              )}
              {r.productName}
            </div>
            {r.article && (
              <div className="muted" style={{ fontSize: '0.8rem' }}>
                {r.article}
              </div>
            )}
          </div>
        ),
      },
      {
        id: 'barcode',
        label: 'Штрихкод',
        sortValue: (r) => r.barcode || '',
        render: (r) => <code>{r.barcode || '—'}</code>,
      },
      {
        id: 'qty',
        label: 'К-сть',
        align: 'right',
        sortValue: (r) => r.quantity,
        render: (r) => (
          <strong style={{ color: r.isLowStock || r.quantity <= 0 ? 'var(--danger)' : undefined }}>
            {r.quantity}
          </strong>
        ),
      },
      {
        id: 'min',
        label: 'Мін.',
        align: 'right',
        sortValue: (r) => r.minQty ?? -1,
        render: (r) => (
          <InlineEditCell
            kind="number"
            value={r.minQty ?? 0}
            display={r.minQty != null ? String(r.minQty) : '—'}
            min={0}
            step="1"
            disabled={!canEditLimits || !warehouseId}
            title="Мін. залишок (inline)"
            onSave={async (minQty) => {
              await patchLimit(r.productId, { minQty })
              toast.success('Мін. залишок збережено')
            }}
          />
        ),
      },
      {
        id: 'max',
        label: 'Макс.',
        align: 'right',
        sortValue: (r) => r.maxQty ?? -1,
        render: (r) => (
          <InlineEditCell
            kind="number"
            value={r.maxQty ?? 0}
            display={r.maxQty != null ? String(r.maxQty) : '—'}
            min={0}
            step="1"
            disabled={!canEditLimits || !warehouseId}
            title="Макс. залишок / ціль замовлення"
            onSave={async (maxQty) => {
              await patchLimit(r.productId, { maxQty })
              toast.success('Макс. залишок збережено')
            }}
          />
        ),
      },
      {
        id: 'reserved',
        label: 'Резерв',
        align: 'right',
        sortValue: (r) => r.reservedQuantity || 0,
        render: (r) => r.reservedQuantity || 0,
      },
      {
        id: 'avail',
        label: 'Вільно',
        align: 'right',
        sortValue: (r) => r.available ?? r.quantity - (r.reservedQuantity || 0),
        render: (r) => r.available ?? r.quantity - (r.reservedQuantity || 0),
      },
      {
        id: 'avg',
        label: 'Сер. закуп',
        align: 'right',
        defaultVisible: false,
        sortValue: (r) => r.avgPurchasePrice,
        render: (r) => r.avgPurchasePrice.toFixed(2),
      },
      {
        id: 'retail',
        label: 'Роздріб',
        align: 'right',
        sortValue: (r) => r.retailPrice,
        render: (r) => r.retailPrice.toFixed(2),
      },
      {
        id: 'value',
        label: 'Сума закуп',
        align: 'right',
        sortValue: (r) => r.stockValue,
        render: (r) => money(r.stockValue),
      },
    ],
    [canEditLimits, warehouseId, toast],
  )

  const moveCols = useMemo<DataColumn<MovementRow>[]>(
    () => [
      {
        id: 'at',
        label: 'Коли',
        sortValue: (m) => m.occurredAt,
        render: (m) => formatDateTime(m.occurredAt),
      },
      {
        id: 'product',
        label: 'Товар',
        sortValue: (m) => m.productName,
        render: (m) => m.productName,
      },
      {
        id: 'kind',
        label: 'Тип',
        sortValue: (m) => m.kind,
        render: (m) => kindLabel[m.kind] || m.kind,
      },
      {
        id: 'qty',
        label: 'К-сть',
        align: 'right',
        sortValue: (m) => m.quantity,
        render: (m) => m.quantity,
      },
      {
        id: 'cost',
        label: 'Собів.',
        align: 'right',
        sortValue: (m) => m.unitCost,
        render: (m) => m.unitCost.toFixed(2),
      },
      {
        id: 'doc',
        label: 'Документ',
        sortValue: (m) => m.documentNumber,
        render: (m) => (
          <span>
            {m.documentNumber}{' '}
            <span className="muted">({DocTypeLabel[m.documentType] || m.documentType})</span>
          </span>
        ),
      },
    ],
    [],
  )

  const lowCols = useMemo<
    DataColumn<{
      productId: string
      product: string
      qty: number
      minQty: number
      maxQty: number
      suggestedOrder: number
    }>[]
  >(
    () => [
      {
        id: 'product',
        label: 'Товар',
        sortValue: (r) => r.product,
        render: (r) => r.product,
      },
      {
        id: 'qty',
        label: 'Залишок',
        align: 'right',
        sortValue: (r) => r.qty,
        render: (r) => <strong style={{ color: 'var(--danger)' }}>{r.qty}</strong>,
      },
      {
        id: 'min',
        label: 'Мін.',
        align: 'right',
        sortValue: (r) => r.minQty,
        render: (r) => r.minQty,
      },
      {
        id: 'max',
        label: 'Макс.',
        align: 'right',
        sortValue: (r) => r.maxQty,
        render: (r) => r.maxQty,
      },
      {
        id: 'order',
        label: 'Замовити',
        align: 'right',
        sortValue: (r) => r.suggestedOrder,
        render: (r) => r.suggestedOrder,
      },
    ],
    [],
  )

  return (
    <div data-testid="warehouse-page">
      <PageHeader
        title="Склад"
        subtitle={
          <>
            Залишки · мін/макс · live SignalR
            {liveAt ? ` · ${formatDateTime(liveAt)}` : ''}
          </>
        }
        breadcrumbs={[{ label: 'Огляд', to: '/' }, { label: 'Склад' }]}
      />
      {error && (
        <ErrorPanel
          message={error}
          onRetry={() => {
            if (tab === 'stock') void loadStock()
            else if (tab === 'movements') void loadMoves()
            else if (tab === 'low') void loadLow()
            else void loadCompare()
          }}
        />
      )}
      {liveFlash && (
        <div className="card live-stock-banner" data-testid="live-stock-banner" style={{ marginBottom: '0.75rem' }}>
          <strong>Live:</strong> {liveFlash}
        </div>
      )}

      {tab === 'stock' && !loading && (
        <div className="grid-2" style={{ marginBottom: '1rem' }}>
          <div className="card">
            <div className="muted">SKU</div>
            <div style={{ fontSize: '1.5rem', fontWeight: 700 }}>{totals.skus}</div>
          </div>
          <div className="card">
            <div className="muted">Сума закупівлі</div>
            <div style={{ fontSize: '1.5rem', fontWeight: 700 }}>{money(totals.value)}</div>
          </div>
          <div className="card">
            <div className="muted">Нижче мінімуму</div>
            <div style={{ fontSize: '1.5rem', fontWeight: 700, color: totals.lowCount ? 'var(--danger)' : undefined }}>
              {totals.lowCount}
            </div>
          </div>
          <div className="card">
            <div className="muted">Дії</div>
            <div className="toolbar" style={{ margin: 0 }}>
              {canEditLimits && (
                <Link className="btn btn-ghost" to="/receipts">
                  Прихід
                </Link>
              )}
              <Link className="btn btn-ghost" to="/stock-limits">
                Ліміти
              </Link>
            </div>
          </div>
        </div>
      )}

      <div className="toolbar">
        <button
          className={`btn ${tab === 'stock' ? 'btn-primary' : 'btn-ghost'}`}
          type="button"
          onClick={() => setTab('stock')}
        >
          Залишки
        </button>
        <button
          className={`btn ${tab === 'low' ? 'btn-primary' : 'btn-ghost'}`}
          type="button"
          onClick={() => setTab('low')}
          data-testid="warehouse-tab-low"
        >
          Низькі {totals.lowCount ? `(${totals.lowCount})` : ''}
        </button>
        <button
          className={`btn ${tab === 'compare' ? 'btn-primary' : 'btn-ghost'}`}
          type="button"
          onClick={() => setTab('compare')}
          data-testid="warehouse-tab-compare"
        >
          Порівняння
        </button>
        <button
          className={`btn ${tab === 'movements' ? 'btn-primary' : 'btn-ghost'}`}
          type="button"
          onClick={() => setTab('movements')}
        >
          Рух
        </button>
        {warehouses.length > 0 && (
          <select
            value={warehouseId}
            onChange={(e) => setWarehouseId(e.target.value)}
            data-testid="warehouse-select"
          >
            {warehouses.map((w) => (
              <option key={w.id} value={w.id}>
                {w.name}
              </option>
            ))}
          </select>
        )}
        {tab === 'movements' && (
          <button
            type="button"
            className="btn btn-ghost"
            data-testid="warehouse-movements-export"
            onClick={() => {
              const qs = new URLSearchParams()
              qs.set('take', '10000')
              if (warehouseId) qs.set('warehouseId', warehouseId)
              void downloadAuthed(`/api/warehouse/movements/export?${qs}`, `movements-${Date.now()}.csv`)
            }}
          >
            CSV
          </button>
        )}
        {tab === 'stock' && (
          <>
            <input
              placeholder="Пошук…"
              value={q}
              onChange={(e) => setQ(e.target.value)}
              onKeyDown={(e) => e.key === 'Enter' && void loadStock(q)}
              data-testid="warehouse-search"
            />
            <label style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: '0.9rem' }}>
              <input
                type="checkbox"
                checked={onlyLow}
                onChange={(e) => setOnlyLow(e.target.checked)}
                data-testid="warehouse-only-low"
              />
              Лише LOW
            </label>
            <button className="btn btn-ghost" type="button" onClick={() => void loadStock(q)} disabled={loading}>
              Оновити
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              data-testid="warehouse-export-xlsx"
              onClick={() => {
                const data = onlyLow ? displayRows : rows
                const table: (string | number)[][] = [
                  ['product', 'article', 'barcode', 'qty', 'available', 'min', 'max', 'value'],
                  ...data.map((r) => [
                    r.productName,
                    r.article || '',
                    r.barcode || '',
                    r.quantity,
                    r.available ?? r.quantity,
                    r.minQty ?? '',
                    r.maxQty ?? '',
                    r.stockValue,
                  ]),
                ]
                void import('../lib/exportExcel').then(({ downloadXlsx }) => {
                  downloadXlsx(`stock-${Date.now()}`, 'stock', table)
                  toast.success('Excel (.xlsx)')
                })
              }}
            >
              Excel
            </button>
          </>
        )}
        {tab === 'movements' && (
          <button className="btn btn-ghost" type="button" onClick={() => void loadMoves()} disabled={loading}>
            Оновити
          </button>
        )}
        {tab === 'low' && (
          <>
            <button className="btn btn-ghost" type="button" onClick={() => void loadLow()} disabled={loading}>
              Оновити
            </button>
            {canEditLimits && (
              <button
                className="btn btn-primary"
                type="button"
                data-testid="warehouse-order-from-low"
                disabled={ordering || !warehouseId}
                onClick={() => void orderFromLow()}
              >
                {ordering ? '…' : 'Замовити постачальнику'}
              </button>
            )}
          </>
        )}
        {tab === 'compare' && (
          <>
            <input
              placeholder="Пошук SKU…"
              value={compareQ}
              onChange={(e) => setCompareQ(e.target.value)}
              data-testid="warehouse-compare-q"
            />
            <button className="btn btn-ghost" type="button" onClick={() => void loadCompare()} disabled={loading}>
              Оновити
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              data-testid="warehouse-compare-xlsx"
              disabled={!compare?.items?.length}
              onClick={() => {
                if (!compare) return
                const header = ['product', 'article', ...compare.warehouses.map((w) => w.name)]
                const table: (string | number)[][] = [
                  header,
                  ...compare.items.map((row) => [
                    row.name,
                    row.article || '',
                    ...row.cells.map((c) => c.qty),
                  ]),
                ]
                void import('../lib/exportExcel').then(({ downloadXlsx }) => {
                  downloadXlsx(`stock-compare-${Date.now()}`, 'compare', table)
                  toast.success('Excel порівняння')
                })
              }}
            >
              Excel
            </button>
          </>
        )}
      </div>

      {tab === 'stock' && (
        <DataTable
          rows={displayRows}
          rowKey={(r) => r.productId}
          storageKey="warehouse-stock-v2"
          loading={loading}
          emptyText={onlyLow ? 'Немає позицій нижче мінімуму' : 'Немає залишків'}
          emptyHint="Зробіть прихід або задайте мін. залишки кліком по колонці «Мін.»"
          maxHeight="min(60vh, 560px)"
          columns={stockCols}
        />
      )}
      {tab === 'movements' && (
        <DataTable
          rows={moves}
          rowKey={(m) => m.id}
          storageKey="warehouse-moves"
          loading={loading}
          emptyText="Рухів ще немає"
          maxHeight="min(60vh, 560px)"
          columns={moveCols}
        />
      )}
      {tab === 'low' && (
        <DataTable
          rows={low}
          rowKey={(r) => r.productId}
          storageKey="warehouse-low"
          loading={loading}
          emptyText="Усе в нормі — немає позицій ≤ мін."
          maxHeight="min(60vh, 560px)"
          columns={lowCols}
        />
      )}
      {tab === 'compare' && (
        <div className="card" data-testid="warehouse-compare" style={{ overflowX: 'auto' }}>
          {!compare || loading ? (
            <p className="muted">Завантаження…</p>
          ) : compare.items.length === 0 ? (
            <p className="muted">Немає товарів</p>
          ) : (
            <table>
              <thead>
                <tr>
                  <th>Товар</th>
                  {compare.warehouses.map((w) => (
                    <th key={w.id}>{w.name}</th>
                  ))}
                  <th>Дія</th>
                </tr>
              </thead>
              <tbody>
                {compare.items.map((row) => (
                  <tr key={row.productId}>
                    <td>
                      {row.anyLow && (
                        <span className="badge badge-draft" style={{ marginRight: 6 }}>
                          LOW
                        </span>
                      )}
                      {row.name}
                      {row.article && (
                        <div className="muted" style={{ fontSize: '0.8rem' }}>
                          {row.article}
                        </div>
                      )}
                    </td>
                    {row.cells.map((c) => (
                      <td key={c.warehouseId} className="money" style={c.isLow ? { color: 'var(--danger)' } : undefined}>
                        {c.qty}
                      </td>
                    ))}
                    <td>
                      {row.cells.length >= 2 && canEditLimits && (
                        <button
                          type="button"
                          className="btn btn-ghost"
                          data-testid="warehouse-transfer-from-compare"
                          onClick={() => {
                            const sorted = [...row.cells].sort((a, b) => b.qty - a.qty)
                            const from = sorted[0]
                            const to = sorted[sorted.length - 1]
                            if (!from || !to || from.warehouseId === to.warehouseId) return
                            const qty = Math.max(1, Math.floor(from.qty / 2) || 1)
                            void transferFromCompare(row.productId, from.warehouseId, to.warehouseId, qty)
                          }}
                        >
                          Перемістити
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
    </div>
  )
}
