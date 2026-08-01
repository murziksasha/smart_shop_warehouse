import { useEffect, useState } from 'react'
import { api, type StockRow, type MovementRow, DocTypeLabel } from '../api/client'

const kindLabel: Record<number, string> = { 1: 'Прихід', 2: 'Витрата', 3: 'Коригування' }

export function WarehousePage() {
  const [tab, setTab] = useState<'stock' | 'movements'>('stock')
  const [rows, setRows] = useState<StockRow[]>([])
  const [moves, setMoves] = useState<MovementRow[]>([])
  const [q, setQ] = useState('')
  const [error, setError] = useState('')

  async function loadStock(search = q) {
    try {
      setRows(await api<StockRow[]>(`/api/warehouse/stock?q=${encodeURIComponent(search)}`))
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function loadMoves() {
    try {
      setMoves(await api<MovementRow[]>('/api/warehouse/movements?take=200'))
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    }
  }

  useEffect(() => {
    loadStock()
    loadMoves()
  }, [])

  return (
    <div>
      <h1 className="page-title">Склад</h1>
      <p className="page-sub">Залишки та рух товару (ledger)</p>
      {error && <div className="error-box">{error}</div>}

      <div className="toolbar">
        <button className={`btn ${tab === 'stock' ? 'btn-primary' : 'btn-ghost'}`} type="button" onClick={() => setTab('stock')}>
          Залишки
        </button>
        <button className={`btn ${tab === 'movements' ? 'btn-primary' : 'btn-ghost'}`} type="button" onClick={() => setTab('movements')}>
          Рух
        </button>
        {tab === 'stock' && (
          <>
            <input
              placeholder="Пошук…"
              value={q}
              onChange={(e) => setQ(e.target.value)}
              onKeyDown={(e) => e.key === 'Enter' && loadStock()}
            />
            <button className="btn btn-ghost" type="button" onClick={() => loadStock()}>
              Оновити
            </button>
          </>
        )}
        {tab === 'movements' && (
          <button className="btn btn-ghost" type="button" onClick={loadMoves}>
            Оновити
          </button>
        )}
      </div>

      {tab === 'stock' && (
        <div className="card" style={{ padding: 0, overflow: 'auto' }}>
          <table>
            <thead>
              <tr>
                <th>Товар</th>
                <th>Штрихкод</th>
                <th>К-сть</th>
                <th>Резерв</th>
                <th>Вільно</th>
                <th>Сер. закуп</th>
                <th>Роздріб</th>
                <th>Сума закуп</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.productId}>
                  <td>{r.productName}</td>
                  <td>
                    <code>{r.barcode || '—'}</code>
                  </td>
                  <td>
                    <strong>{r.quantity}</strong> {r.unit}
                  </td>
                  <td>{r.reservedQuantity ?? 0}</td>
                  <td>{r.available ?? r.quantity}</td>
                  <td>{r.avgPurchasePrice.toFixed(2)}</td>
                  <td>{r.retailPrice.toFixed(2)}</td>
                  <td>{r.stockValue.toFixed(2)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {rows.length === 0 && <div className="empty">Залишків немає — зробіть прихід товару</div>}
        </div>
      )}

      {tab === 'movements' && (
        <div className="card" style={{ padding: 0, overflow: 'auto' }}>
          <table>
            <thead>
              <tr>
                <th>Дата</th>
                <th>Товар</th>
                <th>Тип руху</th>
                <th>К-сть</th>
                <th>Собів.</th>
                <th>Документ</th>
              </tr>
            </thead>
            <tbody>
              {moves.map((m) => (
                <tr key={m.id}>
                  <td>{new Date(m.occurredAt).toLocaleString('uk-UA')}</td>
                  <td>{m.productName}</td>
                  <td>{kindLabel[m.kind] || m.kind}</td>
                  <td>{m.quantity}</td>
                  <td>{m.unitCost.toFixed(2)}</td>
                  <td>
                    {DocTypeLabel[m.documentType] || m.documentType} {m.documentNumber}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {moves.length === 0 && <div className="empty">Рухів ще немає</div>}
        </div>
      )}
    </div>
  )
}
