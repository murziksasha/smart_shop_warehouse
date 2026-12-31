import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { EmptyState } from './EmptyState'
import './DataTable.css'

export type DataColumn<T> = {
  id: string
  label: string
  /** default true */
  defaultVisible?: boolean
  sortable?: boolean
  align?: 'left' | 'right' | 'center'
  width?: string | number
  minWidth?: number
  render: (row: T) => ReactNode
  sortValue?: (row: T) => string | number | null | undefined
  /** Money / qty columns get tabular-nums */
  numeric?: boolean
}

type Props<T> = {
  rows: T[]
  columns: DataColumn<T>[]
  rowKey: (row: T) => string
  storageKey?: string
  emptyText?: string
  emptyHint?: string
  emptyAction?: ReactNode
  maxHeight?: number | string
  onExportCsv?: () => void
  toolbarExtra?: ReactNode
  loading?: boolean
  /** Client-side page size (0 = all). With serverTotal — only page size for UI. */
  pageSize?: number
  /** Wave 22: server-side total count (enables server pager) */
  serverTotal?: number
  /** 0-based page index when server-driven */
  serverPage?: number
  onServerPageChange?: (page: number) => void
  /** Selected row keys for bulk bar */
  selectedKeys?: Set<string>
  onSelectedKeysChange?: (next: Set<string>) => void
  bulkActions?: ReactNode
  /** Freeze first data column after selection */
  freezeFirst?: boolean
}

function loadVisible(storageKey: string | undefined, columns: { id: string; defaultVisible?: boolean }[]) {
  if (storageKey) {
    try {
      const raw = localStorage.getItem(`sft_dt_cols_${storageKey}`)
      if (raw) {
        const parsed = JSON.parse(raw) as Record<string, boolean>
        return new Set(columns.filter((c) => parsed[c.id] !== false).map((c) => c.id))
      }
    } catch {
      /* ignore */
    }
  }
  return new Set(columns.filter((c) => c.defaultVisible !== false).map((c) => c.id))
}

function loadOrder(storageKey: string | undefined, columns: { id: string }[]): string[] {
  if (storageKey) {
    try {
      const raw = localStorage.getItem(`sft_dt_order_${storageKey}`)
      if (raw) {
        const parsed = JSON.parse(raw) as string[]
        const ids = columns.map((c) => c.id)
        const ordered = parsed.filter((id) => ids.includes(id))
        for (const id of ids) if (!ordered.includes(id)) ordered.push(id)
        return ordered
      }
    } catch {
      /* ignore */
    }
  }
  return columns.map((c) => c.id)
}

function loadWidths(storageKey: string | undefined): Record<string, number> {
  if (!storageKey) return {}
  try {
    return JSON.parse(localStorage.getItem(`sft_dt_widths_${storageKey}`) || '{}') as Record<string, number>
  } catch {
    return {}
  }
}

export function DataTable<T>({
  rows,
  columns,
  rowKey,
  storageKey,
  emptyText = 'Немає даних',
  emptyHint,
  emptyAction,
  maxHeight = 480,
  onExportCsv,
  toolbarExtra,
  loading,
  pageSize = 50,
  serverTotal,
  serverPage = 0,
  onServerPageChange,
  selectedKeys,
  onSelectedKeysChange,
  bulkActions,
  freezeFirst = true,
}: Props<T>) {
  const serverMode = typeof serverTotal === 'number' && !!onServerPageChange
  const [visible, setVisible] = useState(() => loadVisible(storageKey, columns))
  const [order, setOrder] = useState(() => loadOrder(storageKey, columns))
  const [widths, setWidths] = useState(() => loadWidths(storageKey))
  const [sortId, setSortId] = useState<string | null>(null)
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('asc')
  const [colsOpen, setColsOpen] = useState(false)
  const [page, setPage] = useState(0)
  const dragCol = useRef<string | null>(null)
  const resizeRef = useRef<{ id: string; startX: number; startW: number } | null>(null)

  // Keep order in sync when columns change
  useEffect(() => {
    setOrder((prev) => {
      const ids = columns.map((c) => c.id)
      const next = prev.filter((id) => ids.includes(id))
      for (const id of ids) if (!next.includes(id)) next.push(id)
      return next
    })
  }, [columns])

  const orderedCols = useMemo(() => {
    const map = new Map(columns.map((c) => [c.id, c]))
    return order.map((id) => map.get(id)).filter((c): c is DataColumn<T> => !!c && visible.has(c.id))
  }, [columns, order, visible])

  const sorted = useMemo(() => {
    if (!sortId) return rows
    const col = columns.find((c) => c.id === sortId)
    if (!col) return rows
    const getter =
      col.sortValue ??
      ((row: T) => {
        const v = col.render(row)
        return typeof v === 'string' || typeof v === 'number' ? v : String(v ?? '')
      })
    const copy = [...rows]
    copy.sort((a, b) => {
      const av = getter(a)
      const bv = getter(b)
      if (av == null && bv == null) return 0
      if (av == null) return 1
      if (bv == null) return -1
      let cmp = 0
      if (typeof av === 'number' && typeof bv === 'number') cmp = av - bv
      else cmp = String(av).localeCompare(String(bv), 'uk', { numeric: true, sensitivity: 'base' })
      return sortDir === 'asc' ? cmp : -cmp
    })
    return copy
  }, [rows, sortId, sortDir, columns])

  const totalRows = serverMode ? serverTotal! : sorted.length
  const pageCount =
    pageSize > 0 ? Math.max(1, Math.ceil(totalRows / pageSize)) : 1
  const safePage = serverMode
    ? Math.min(serverPage, pageCount - 1)
    : Math.min(page, pageCount - 1)
  const paged = serverMode
    ? sorted
    : pageSize > 0
      ? sorted.slice(safePage * pageSize, safePage * pageSize + pageSize)
      : sorted

  useEffect(() => {
    if (!serverMode) setPage(0)
  }, [rows, pageSize, sortId, sortDir, serverMode])

  function goPage(p: number) {
    const next = Math.max(0, Math.min(pageCount - 1, p))
    if (serverMode) onServerPageChange?.(next)
    else setPage(next)
  }

  function persistVisible(next: Set<string>) {
    if (!storageKey) return
    const map: Record<string, boolean> = {}
    for (const c of columns) map[c.id] = next.has(c.id)
    localStorage.setItem(`sft_dt_cols_${storageKey}`, JSON.stringify(map))
  }

  function persistOrder(next: string[]) {
    if (storageKey) localStorage.setItem(`sft_dt_order_${storageKey}`, JSON.stringify(next))
  }

  function persistWidths(next: Record<string, number>) {
    if (storageKey) localStorage.setItem(`sft_dt_widths_${storageKey}`, JSON.stringify(next))
  }

  function toggleCol(id: string) {
    setVisible((prev) => {
      const next = new Set(prev)
      if (next.has(id)) {
        if (next.size <= 1) return prev
        next.delete(id)
      } else next.add(id)
      persistVisible(next)
      return next
    })
  }

  function onHeaderClick(col: DataColumn<T>) {
    if (col.sortable === false) return
    if (sortId === col.id) setSortDir((d) => (d === 'asc' ? 'desc' : 'asc'))
    else {
      setSortId(col.id)
      setSortDir('asc')
    }
  }

  function resetCols() {
    const next = new Set(columns.filter((c) => c.defaultVisible !== false).map((c) => c.id))
    setVisible(next)
    const ord = columns.map((c) => c.id)
    setOrder(ord)
    setWidths({})
    persistVisible(next)
    persistOrder(ord)
    persistWidths({})
  }

  function onDragStart(id: string) {
    dragCol.current = id
  }

  function onDragOver(e: React.DragEvent, overId: string) {
    e.preventDefault()
    const from = dragCol.current
    if (!from || from === overId) return
    setOrder((prev) => {
      const next = [...prev]
      const fi = next.indexOf(from)
      const ti = next.indexOf(overId)
      if (fi < 0 || ti < 0) return prev
      next.splice(fi, 1)
      next.splice(ti, 0, from)
      persistOrder(next)
      return next
    })
    dragCol.current = overId
  }

  function startResize(e: React.MouseEvent, id: string) {
    e.preventDefault()
    e.stopPropagation()
    const th = (e.target as HTMLElement).closest('th')
    const startW = th?.getBoundingClientRect().width || 120
    resizeRef.current = { id, startX: e.clientX, startW }
    const onMove = (ev: MouseEvent) => {
      if (!resizeRef.current) return
      const { id: colId, startX, startW: sw } = resizeRef.current
      const w = Math.max(60, sw + (ev.clientX - startX))
      setWidths((prev) => {
        const next = { ...prev, [colId]: w }
        persistWidths(next)
        return next
      })
    }
    const onUp = () => {
      resizeRef.current = null
      window.removeEventListener('mousemove', onMove)
      window.removeEventListener('mouseup', onUp)
    }
    window.addEventListener('mousemove', onMove)
    window.addEventListener('mouseup', onUp)
  }

  function toggleAllPage() {
    if (!onSelectedKeysChange || !selectedKeys) return
    const keys = paged.map(rowKey)
    const allOn = keys.every((k) => selectedKeys.has(k))
    const next = new Set(selectedKeys)
    if (allOn) keys.forEach((k) => next.delete(k))
    else keys.forEach((k) => next.add(k))
    onSelectedKeysChange(next)
  }

  const selCount = selectedKeys?.size ?? 0

  return (
    <div className="dt" data-testid="data-table">
      <div className="dt-toolbar">
        <button className="btn btn-ghost" type="button" onClick={() => setColsOpen((v) => !v)}>
          Колонки ({orderedCols.length}/{columns.length})
        </button>
        {colsOpen && (
          <button className="btn btn-ghost" type="button" onClick={resetCols}>
            Скинути
          </button>
        )}
        {onExportCsv && (
          <button className="btn btn-ghost" type="button" onClick={onExportCsv} disabled={sorted.length === 0}>
            CSV
          </button>
        )}
        <span className="muted dt-count">
          {loading ? 'Завантаження…' : `${totalRows} рядків`}
          {pageSize > 0 && totalRows > pageSize
            ? ` · ст. ${safePage + 1}/${pageCount}`
            : ''}
          {serverMode ? ' · server' : ''}
        </span>
        {toolbarExtra}
      </div>
      {colsOpen && (
        <div className="dt-cols card">
          <div className="muted" style={{ width: '100%', fontSize: '0.8rem' }}>
            Перетягніть заголовок колонки для порядку · тягніть край для ширини
          </div>
          {order.map((id) => {
            const c = columns.find((x) => x.id === id)
            if (!c) return null
            return (
              <label key={c.id} className="dt-col-item">
                <input type="checkbox" checked={visible.has(c.id)} onChange={() => toggleCol(c.id)} />
                {c.label}
              </label>
            )
          })}
        </div>
      )}

      {selCount > 0 && (bulkActions || onSelectedKeysChange) && (
        <div className="dt-bulk-bar" data-testid="dt-bulk-bar" role="toolbar" aria-label="Масові дії">
          <span className="dt-bulk-count">Обрано {selCount}</span>
          {bulkActions}
          {onSelectedKeysChange && (
            <button
              type="button"
              className="btn btn-ghost"
              onClick={() => onSelectedKeysChange(new Set())}
            >
              Зняти
            </button>
          )}
        </div>
      )}

      <div className="dt-scroll card" style={{ maxHeight, padding: 0 }}>
        {loading ? (
          <div className="dt-loading">
            {Array.from({ length: 6 }).map((_, i) => (
              <div key={i} className="skeleton dt-skel-row" />
            ))}
          </div>
        ) : (
          <>
            <table className={`dt-table${freezeFirst ? ' dt-freeze' : ''}`}>
              <thead>
                <tr>
                  {onSelectedKeysChange && selectedKeys && (
                    <th className="dt-sel-col" scope="col">
                      <input
                        type="checkbox"
                        aria-label="Обрати сторінку"
                        checked={paged.length > 0 && paged.every((r) => selectedKeys.has(rowKey(r)))}
                        onChange={toggleAllPage}
                      />
                    </th>
                  )}
                  {orderedCols.map((c, idx) => {
                    const w = widths[c.id] ?? c.width
                    return (
                      <th
                        key={c.id}
                        style={{
                          textAlign: c.align || 'left',
                          width: w,
                          minWidth: c.minWidth || 60,
                          cursor: c.sortable === false ? 'default' : 'pointer',
                        }}
                        onClick={() => onHeaderClick(c)}
                        scope="col"
                        draggable
                        onDragStart={() => onDragStart(c.id)}
                        onDragOver={(e) => onDragOver(e, c.id)}
                        className={idx === 0 && freezeFirst ? 'dt-frozen' : undefined}
                      >
                        <span className="dt-th-label">
                          {c.label}
                          {sortId === c.id ? (sortDir === 'asc' ? ' ▲' : ' ▼') : ''}
                        </span>
                        <span
                          className="dt-col-resizer"
                          onMouseDown={(e) => startResize(e, c.id)}
                          onClick={(e) => e.stopPropagation()}
                        />
                      </th>
                    )
                  })}
                </tr>
              </thead>
              <tbody>
                {paged.map((row) => {
                  const key = rowKey(row)
                  const selected = selectedKeys?.has(key)
                  return (
                    <tr key={key} className={selected ? 'dt-row-selected' : undefined}>
                      {onSelectedKeysChange && selectedKeys && (
                        <td className="dt-sel-col">
                          <input
                            type="checkbox"
                            checked={!!selected}
                            onChange={() => {
                              const next = new Set(selectedKeys)
                              if (next.has(key)) next.delete(key)
                              else next.add(key)
                              onSelectedKeysChange(next)
                            }}
                            aria-label="Обрати рядок"
                          />
                        </td>
                      )}
                      {orderedCols.map((c, idx) => (
                        <td
                          key={c.id}
                          style={{
                            textAlign: c.align || 'left',
                            width: widths[c.id] ?? c.width,
                          }}
                          className={[
                            c.numeric || c.align === 'right' ? 'money' : '',
                            idx === 0 && freezeFirst ? 'dt-frozen' : '',
                          ]
                            .filter(Boolean)
                            .join(' ')}
                        >
                          {c.render(row)}
                        </td>
                      ))}
                    </tr>
                  )
                })}
              </tbody>
            </table>
            {sorted.length === 0 && (
              <EmptyState title={emptyText} description={emptyHint} action={emptyAction} />
            )}
          </>
        )}
      </div>

      {pageSize > 0 && totalRows > pageSize && (
        <div className="dt-pager" data-testid="dt-pager">
          <button
            type="button"
            className="btn btn-ghost"
            disabled={safePage <= 0}
            onClick={() => goPage(safePage - 1)}
          >
            ← Назад
          </button>
          <span className="muted">
            {safePage * pageSize + 1}–{Math.min((safePage + 1) * pageSize, totalRows)} з {totalRows}
          </span>
          <button
            type="button"
            className="btn btn-ghost"
            disabled={safePage >= pageCount - 1}
            onClick={() => goPage(safePage + 1)}
          >
            Далі →
          </button>
        </div>
      )}
    </div>
  )
}
