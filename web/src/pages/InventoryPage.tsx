import { useEffect, useMemo, useState, type FormEvent } from 'react'
import { api, type StockRow, type Warehouse, type Doc, DocumentType, money } from '../api/client'

type InvLine = { productId: string; name: string; bookQty: number; factQty: number; avg: number }

type VarianceReport = {
  documentId?: string
  number?: string
  totalSkus?: number
  equalCount?: number
  surplusCount?: number
  shortageCount?: number
  surplusValue?: number
  shortageValue?: number
  netVarianceValue?: number
  lines?: Array<{
    productId: string
    name: string
    bookQty: number
    factQty: number
    varianceQty: number
    varianceValue: number
  }>
  message?: string
}

export function InventoryPage() {
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [lines, setLines] = useState<InvLine[]>([])
  const [docs, setDocs] = useState<Doc[]>([])
  const [error, setError] = useState('')
  const [ok, setOk] = useState('')
  const [onlyDiff, setOnlyDiff] = useState(false)
  const [report, setReport] = useState<VarianceReport | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    Promise.all([
      api<Warehouse[]>('/api/warehouse/warehouses'),
      api<Doc[]>(`/api/documents?type=${DocumentType.Inventory}`),
    ]).then(([w, d]) => {
      setWarehouses(w)
      setDocs(d)
      if (w[0]) setWarehouseId(w[0].id)
    }).catch((e) => setError(e.message))
  }, [])

  const visible = useMemo(
    () => (onlyDiff ? lines.filter((l) => l.factQty !== l.bookQty) : lines),
    [lines, onlyDiff],
  )

  const summary = useMemo(() => {
    let surplus = 0
    let shortage = 0
    let surplusVal = 0
    let shortageVal = 0
    for (const l of lines) {
      const d = l.factQty - l.bookQty
      const v = d * l.avg
      if (d > 0) {
        surplus++
        surplusVal += v
      } else if (d < 0) {
        shortage++
        shortageVal += v
      }
    }
    return {
      surplus,
      shortage,
      equal: lines.length - surplus - shortage,
      surplusVal,
      shortageVal,
      net: surplusVal + shortageVal,
    }
  }, [lines])

  async function loadStock() {
    setError('')
    setReport(null)
    try {
      const stock = await api<StockRow[]>(`/api/warehouse/stock?warehouseId=${warehouseId}`)
      setLines(
        stock.map((s) => ({
          productId: s.productId,
          name: s.productName,
          bookQty: s.quantity,
          factQty: s.quantity,
          avg: s.avgPurchasePrice,
        })),
      )
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function loadLastReport() {
    setError('')
    try {
      const r = await api<VarianceReport>(`/api/inventory/last-report?warehouseId=${warehouseId}`)
      setReport(r)
      if (r.message) setOk(r.message)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка звіту')
    }
  }

  async function submit(e: FormEvent, postImmediately: boolean, onlyDiffLines: boolean) {
    e.preventDefault()
    setError('')
    setOk('')
    setBusy(true)
    try {
      const payloadLines = (onlyDiffLines ? lines.filter((l) => l.factQty !== l.bookQty) : lines).map((l) => ({
        productId: l.productId,
        factQty: l.factQty,
        bookQty: l.bookQty,
      }))
      if (payloadLines.length === 0) {
        setError(onlyDiffLines ? 'Немає розбіжностей' : 'Немає рядків')
        return
      }
      const doc = await api<Doc>('/api/inventory/recount', {
        method: 'POST',
        body: JSON.stringify({
          warehouseId,
          onlyDiff: onlyDiffLines,
          postImmediately,
          comment: onlyDiffLines ? 'Перерахунок (розбіжності)' : 'Інвентаризація',
          lines: payloadLines,
        }),
      })
      setOk(
        postImmediately
          ? `Проведено ${doc.number} · різниця ${money(doc.totalAmount)}`
          : `Чернетка ${doc.number} збережена (проведіть у Документах)`,
      )
      setDocs(await api<Doc[]>(`/api/documents?type=${DocumentType.Inventory}`))
      if (postImmediately) {
        const r = await api<VarianceReport>(`/api/inventory/report/${doc.id}`)
        setReport(r)
        await loadStock()
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    } finally {
      setBusy(false)
    }
  }

  async function openDocReport(id: string) {
    setError('')
    try {
      setReport(await api<VarianceReport>(`/api/inventory/report/${id}`))
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    }
  }

  function exportCsv() {
    const rows = [
      ['Товар', 'Облік', 'Факт', 'Різниця', 'Сума'],
      ...visible.map((l) => [
        l.name,
        String(l.bookQty),
        String(l.factQty),
        String(l.factQty - l.bookQty),
        ((l.factQty - l.bookQty) * l.avg).toFixed(2),
      ]),
    ]
    const csv = rows.map((r) => r.map((c) => `"${String(c).replace(/"/g, '""')}"`).join(';')).join('\n')
    const blob = new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8' })
    const a = document.createElement('a')
    const url = URL.createObjectURL(blob)
    a.href = url
    a.download = `inventory-variance-${new Date().toISOString().slice(0, 10)}.csv`
    a.click()
    URL.revokeObjectURL(url)
  }

  return (
    <div data-testid="inventory-page">
      <div className="page-header" data-testid="page-header">
        <h1 className="page-title">Інвентаризація</h1>
        <p className="page-sub">Факт vs облік · звіт розбіжностей · перерахунок</p>
      </div>
      {error && (
        <div className="error-box" role="alert">
          {error}
        </div>
      )}
      {ok && (
        <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>
          {ok}
        </div>
      )}

      <div className="toolbar">
        <select value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
          {warehouses.map((w) => (
            <option key={w.id} value={w.id}>
              {w.name}
            </option>
          ))}
        </select>
        <button className="btn btn-primary" type="button" onClick={loadStock}>
          Завантажити залишки
        </button>
        <button className="btn btn-ghost" type="button" onClick={loadLastReport}>
          Останній звіт
        </button>
        <label style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
          <input type="checkbox" checked={onlyDiff} onChange={(e) => setOnlyDiff(e.target.checked)} />
          Лише розбіжності
        </label>
        {lines.length > 0 && (
          <button className="btn btn-ghost" type="button" onClick={exportCsv}>
            CSV
          </button>
        )}
      </div>

      {lines.length > 0 && (
        <div className="card" style={{ marginBottom: 12 }}>
          <strong>Підсумок перерахунку:</strong>{' '}
          рівно {summary.equal} · надлишок {summary.surplus} ({money(summary.surplusVal)}) · нестача{' '}
          {summary.shortage} ({money(summary.shortageVal)}) · нетто {money(summary.net)}
        </div>
      )}

      {lines.length > 0 && (
        <form className="card" style={{ padding: 0, marginBottom: '1rem' }}>
          <table>
            <thead>
              <tr>
                <th>Товар</th>
                <th>Облік</th>
                <th>Факт</th>
                <th>Різниця</th>
                <th>Σ собівартість</th>
              </tr>
            </thead>
            <tbody>
              {visible.map((l) => {
                const d = l.factQty - l.bookQty
                return (
                  <tr key={l.productId}>
                    <td>{l.name}</td>
                    <td>{l.bookQty}</td>
                    <td>
                      <input
                        type="number"
                        min={0}
                        step={1}
                        style={{ width: 100 }}
                        value={l.factQty}
                        onChange={(e) =>
                          setLines((prev) =>
                            prev.map((x) =>
                              x.productId === l.productId ? { ...x, factQty: Number(e.target.value) } : x,
                            ),
                          )
                        }
                      />
                    </td>
                    <td style={{ color: d === 0 ? undefined : d > 0 ? 'var(--status-ok-fg)' : 'var(--status-err-fg)' }}>
                      {d.toFixed(3)}
                    </td>
                    <td style={{ color: d === 0 ? undefined : d > 0 ? 'var(--status-ok-fg)' : 'var(--status-err-fg)' }}>
                      {(d * l.avg).toFixed(2)}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
          <div style={{ padding: '1rem', display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <button
              className="btn btn-success"
              type="button"
              disabled={busy}
              onClick={(e) => submit(e, true, false)}
            >
              Провести все
            </button>
            <button
              className="btn btn-primary"
              type="button"
              disabled={busy}
              onClick={(e) => submit(e, true, true)}
            >
              Провести лише розбіжності
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              disabled={busy}
              onClick={(e) => submit(e, false, onlyDiff)}
            >
              Зберегти чернетку
            </button>
          </div>
        </form>
      )}

      {report && (
        <div className="card" style={{ marginBottom: 12 }}>
          <h3 style={{ marginTop: 0 }}>
            Звіт розбіжностей {report.number ? `· ${report.number}` : ''}
          </h3>
          {report.message && <p>{report.message}</p>}
          {report.totalSkus != null && (
            <p className="page-sub">
              SKU {report.totalSkus} · рівно {report.equalCount} · +{report.surplusCount} / −
              {report.shortageCount} · нетто {money(report.netVarianceValue ?? 0)}
            </p>
          )}
          {report.lines && report.lines.length > 0 && (
            <table>
              <thead>
                <tr>
                  <th>Товар</th>
                  <th>Облік</th>
                  <th>Факт</th>
                  <th>Δ</th>
                  <th>Σ</th>
                </tr>
              </thead>
              <tbody>
                {report.lines
                  .filter((l) => l.varianceQty !== 0)
                  .map((l) => (
                    <tr key={l.productId}>
                      <td>{l.name}</td>
                      <td>{l.bookQty}</td>
                      <td>{l.factQty}</td>
                      <td style={{ color: l.varianceQty > 0 ? 'var(--status-ok-fg)' : 'var(--status-err-fg)' }}>
                        {l.varianceQty}
                      </td>
                      <td>{l.varianceValue?.toFixed?.(2) ?? l.varianceValue}</td>
                    </tr>
                  ))}
              </tbody>
            </table>
          )}
        </div>
      )}

      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th>Номер</th>
              <th>Дата</th>
              <th>Різниця (собів.)</th>
              <th>Статус</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {docs.map((d) => (
              <tr key={d.id}>
                <td>{d.number}</td>
                <td>{new Date(d.documentDate).toLocaleString('uk-UA')}</td>
                <td>{d.totalAmount.toFixed(2)}</td>
                <td>
                  <span className="badge badge-ok">{d.status === 1 ? 'Проведено' : d.status === 0 ? 'Чернетка' : 'Інше'}</span>
                </td>
                <td>
                  <button className="btn btn-ghost" type="button" onClick={() => openDocReport(d.id)}>
                    Звіт
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}
