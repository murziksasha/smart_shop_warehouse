import { useMemo, useState } from 'react'
import './DataTable.css'

export type DataColumn<T> = {
  id: string
  label: string
  /** default true */
  defaultVisible?: boolean
  sortable?: boolean
  align?: 'left' | 'right' | 'center'
  width?: string | number
  render: (row: T) => React.ReactNode
  sortValue?: (row: T) => string | number | null | undefined
}

type Props<T> = {
  rows: T[]
  columns: DataColumn<T>[]
  rowKey: (row: T) => string
  storageKey?: string
  emptyText?: string
  maxHeight?: number | string
  onExportCsv?: () => void
  toolbarExtra?: React.ReactNode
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

export function DataTable<T>({
  rows,
  columns,
  rowKey,
  storageKey,
  emptyText = 'Немає даних',
  maxHeight = 480,
  onExportCsv,
  toolbarExtra,
}: Props<T>) {
  const [visible, setVisible] = useState(() => loadVisible(storageKey, columns))
  const [sortId, setSortId] = useState<string | null>(null)
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('asc')
  const [colsOpen, setColsOpen] = useState(false)

  const visibleCols = useMemo(
    () => columns.filter((c) => visible.has(c.id)),
    [columns, visible],
  )

  const sorted = useMemo(() => {
    if (!sortId) return rows
    const col = columns.find((c) => c.id === sortId)
    if (!col) return rows
    const getter = col.sortValue ?? ((row: T) => {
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

  function toggleCol(id: string) {
    setVisible((prev) => {
      const next = new Set(prev)
      if (next.has(id)) {
        if (next.size <= 1) return prev
        next.delete(id)
      } else next.add(id)
      if (storageKey) {
        const map: Record<string, boolean> = {}
        for (const c of columns) map[c.id] = next.has(c.id)
        localStorage.setItem(`sft_dt_cols_${storageKey}`, JSON.stringify(map))
      }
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

  return (
    <div className="dt">
      <div className="dt-toolbar">
        <button className="btn btn-ghost" type="button" onClick={() => setColsOpen((v) => !v)}>
          Колонки ({visibleCols.length}/{columns.length})
        </button>
        {onExportCsv && (
          <button className="btn btn-ghost" type="button" onClick={onExportCsv}>
            CSV
          </button>
        )}
        <span className="muted" style={{ marginLeft: 'auto', fontSize: '0.85rem' }}>
          {sorted.length} рядків
        </span>
        {toolbarExtra}
      </div>
      {colsOpen && (
        <div className="dt-cols card">
          {columns.map((c) => (
            <label key={c.id} className="dt-col-item">
              <input type="checkbox" checked={visible.has(c.id)} onChange={() => toggleCol(c.id)} />
              {c.label}
            </label>
          ))}
        </div>
      )}
      <div className="dt-scroll card" style={{ maxHeight, padding: 0 }}>
        <table className="dt-table">
          <thead>
            <tr>
              {visibleCols.map((c) => (
                <th
                  key={c.id}
                  style={{
                    textAlign: c.align || 'left',
                    width: c.width,
                    cursor: c.sortable === false ? 'default' : 'pointer',
                  }}
                  onClick={() => onHeaderClick(c)}
                >
                  {c.label}
                  {sortId === c.id ? (sortDir === 'asc' ? ' ▲' : ' ▼') : ''}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {sorted.map((row) => (
              <tr key={rowKey(row)}>
                {visibleCols.map((c) => (
                  <td key={c.id} style={{ textAlign: c.align || 'left' }}>
                    {c.render(row)}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
        {sorted.length === 0 && <div className="empty">{emptyText}</div>}
      </div>
    </div>
  )
}
