import { useEffect, useState, type FormEvent } from 'react'
import { api, money, type Partner, type Product, type Warehouse } from '../api/client'

type OrderRow = {
  id: string
  number: string
  status: number
  documentDate: string
  totalAmount: number
  partnerName?: string
  comment?: string
}

export function SupplierOrdersPage() {
  const [items, setItems] = useState<OrderRow[]>([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [partners, setPartners] = useState<Partner[]>([])
  const [products, setProducts] = useState<Product[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [partnerId, setPartnerId] = useState('')
  const [productId, setProductId] = useState('')
  const [qty, setQty] = useState(1)
  const [price, setPrice] = useState(0)
  const [lines, setLines] = useState<{ productId: string; name: string; quantity: number; purchasePrice: number }[]>([])
  const [comment, setComment] = useState('')
  const [err, setErr] = useState('')
  const [msg, setMsg] = useState('')

  async function load() {
    const [o, w, p, pr] = await Promise.all([
      api<OrderRow[]>('/api/supplier-orders'),
      api<Warehouse[]>('/api/warehouse/warehouses'),
      api<Partner[]>('/api/partners?kind=2'),
      api<Product[]>('/api/products'),
    ])
    setItems(o)
    setWarehouses(w)
    setPartners(p)
    setProducts(pr)
    if (!warehouseId && w[0]) setWarehouseId(w[0].id)
  }

  useEffect(() => {
    load().catch((e) => setErr(e.message))
  }, [])

  function addLine() {
    const p = products.find((x) => x.id === productId)
    if (!p || qty <= 0) return
    setLines((prev) => [
      ...prev,
      { productId: p.id, name: p.name, quantity: qty, purchasePrice: price || p.purchasePrice },
    ])
    setQty(1)
  }

  async function submit(e: FormEvent) {
    e.preventDefault()
    setErr('')
    setMsg('')
    try {
      const res = await api<{ number: string }>('/api/supplier-orders', {
        method: 'POST',
        body: JSON.stringify({
          warehouseId,
          partnerId: partnerId || null,
          comment,
          lines: lines.map((l) => ({
            productId: l.productId,
            quantity: l.quantity,
            price: l.purchasePrice,
            purchasePrice: l.purchasePrice,
          })),
        }),
      })
      setMsg(`Створено ${res.number} (чернетка приходу)`)
      setLines([])
      setComment('')
      await load()
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Замовлення постачальнику</h1>
      <p className="page-sub">Чернетка приходу з позначкою замовлення — проведіть після отримання товару</p>
      {err && <div className="error-box">{err}</div>}
      {msg && (
        <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>
          {msg}
        </div>
      )}

      <form className="card" onSubmit={submit} style={{ marginBottom: '1.25rem' }}>
        <div className="grid-2">
          <label className="field">
            <span className="muted">Склад</span>
            <select required value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name}
                </option>
              ))}
            </select>
          </label>
          <label className="field">
            <span className="muted">Постачальник</span>
            <select value={partnerId} onChange={(e) => setPartnerId(e.target.value)}>
              <option value="">—</option>
              {partners.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
          </label>
        </div>
        <div className="toolbar" style={{ marginTop: 8 }}>
          <select value={productId} onChange={(e) => setProductId(e.target.value)} style={{ minWidth: 200 }}>
            <option value="">Товар…</option>
            {products.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
          <input type="number" min={0.001} step="0.001" value={qty} onChange={(e) => setQty(Number(e.target.value))} style={{ width: 90 }} />
          <input
            type="number"
            min={0}
            step="0.01"
            placeholder="Закупівля"
            value={price}
            onChange={(e) => setPrice(Number(e.target.value))}
            style={{ width: 110 }}
          />
          <button className="btn btn-ghost" type="button" onClick={addLine}>
            + рядок
          </button>
        </div>
        <ul>
          {lines.map((l, i) => (
            <li key={i}>
              {l.name} × {l.quantity} @ {money(l.purchasePrice)}{' '}
              <button className="btn btn-ghost" type="button" onClick={() => setLines((p) => p.filter((_, j) => j !== i))}>
                ×
              </button>
            </li>
          ))}
        </ul>
        <input
          placeholder="Коментар"
          value={comment}
          onChange={(e) => setComment(e.target.value)}
          style={{ width: '100%', marginBottom: 8 }}
        />
        <button className="btn btn-primary" type="submit" disabled={!lines.length}>
          Створити замовлення
        </button>
      </form>

      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th>Номер</th>
              <th>Дата</th>
              <th>Постачальник</th>
              <th>Сума</th>
              <th>Статус</th>
            </tr>
          </thead>
          <tbody>
            {items.map((o) => (
              <tr key={o.id}>
                <td>{o.number}</td>
                <td>{new Date(o.documentDate).toLocaleString('uk-UA')}</td>
                <td>{o.partnerName || '—'}</td>
                <td>{money(o.totalAmount)}</td>
                <td>{o.status === 1 ? 'Проведено' : o.status === 2 ? 'Скасовано' : 'Чернетка'}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {items.length === 0 && <div className="empty">Замовлень ще немає</div>}
      </div>
    </div>
  )
}
