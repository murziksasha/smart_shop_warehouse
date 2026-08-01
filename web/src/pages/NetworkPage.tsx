import { useEffect, useState, type FormEvent } from 'react'
import { api } from '../api/client'

type Center = {
  id: string
  name: string
  code: string
  isWarehouse: boolean
  isActive: boolean
  warehouses: { id: string; name: string; isDefault: boolean }[]
}

type Matrix = {
  warehouses: { id: string; name: string; center?: string }[]
  rows: {
    productId: string
    name: string
    barcode?: string
    cells: { warehouseId: string; qty: number; reserved: number; available: number }[]
  }[]
}

export function NetworkPage() {
  const [tree, setTree] = useState<Center[]>([])
  const [matrix, setMatrix] = useState<Matrix | null>(null)
  const [err, setErr] = useState('')
  const [form, setForm] = useState({ name: '', code: '', isWarehouse: false })

  async function load() {
    setTree(await api('/api/network/tree'))
    setMatrix(await api('/api/network/stock-matrix'))
  }

  useEffect(() => {
    load().catch((e) => setErr(e.message))
  }, [])

  async function create(e: FormEvent) {
    e.preventDefault()
    try {
      await api('/api/network/centers', { method: 'POST', body: JSON.stringify(form) })
      setForm({ name: '', code: '', isWarehouse: false })
      await load()
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Торгова мережа</h1>
      <p className="page-sub">Центри обліку, склади, залишки по точках</p>
      {err && <div className="error-box">{err}</div>}

      <form className="card" onSubmit={create} style={{ marginBottom: '1rem' }}>
        <h3 style={{ marginTop: 0 }}>Новий центр обліку</h3>
        <div className="grid-2">
          <input required placeholder="Назва" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          <input required placeholder="Код (SHOP3)" value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} />
        </div>
        <label style={{ display: 'flex', gap: 8, marginTop: 8, alignItems: 'center' }}>
          <input type="checkbox" checked={form.isWarehouse} onChange={(e) => setForm({ ...form, isWarehouse: e.target.checked })} />
          Це центральний склад
        </label>
        <button className="btn btn-success" type="submit" style={{ marginTop: 8 }}>
          Додати
        </button>
      </form>

      <div className="grid-2" style={{ marginBottom: '1rem' }}>
        {tree.map((c) => (
          <div className="card" key={c.id}>
            <strong>
              {c.name} <span className="muted">({c.code})</span>
            </strong>
            <div className="muted" style={{ fontSize: '0.85rem' }}>
              {c.isWarehouse ? 'Склад' : 'Магазин'}
            </div>
            <ul style={{ margin: '0.5rem 0 0', paddingLeft: '1.2rem' }}>
              {c.warehouses.map((w) => (
                <li key={w.id}>
                  {w.name} {w.isDefault ? '· default' : ''}
                </li>
              ))}
            </ul>
          </div>
        ))}
      </div>

      {matrix && (
        <div className="card" style={{ padding: 0, overflow: 'auto' }}>
          <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>Матриця залишків</h3>
          <table>
            <thead>
              <tr>
                <th>Товар</th>
                {matrix.warehouses.map((w) => (
                  <th key={w.id}>
                    {w.name}
                    <div className="muted" style={{ fontSize: '0.7rem', fontWeight: 400 }}>
                      {w.center}
                    </div>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {matrix.rows.map((r) => (
                <tr key={r.productId}>
                  <td>{r.name}</td>
                  {r.cells.map((c) => (
                    <td key={c.warehouseId}>
                      <strong>{c.available}</strong>
                      {c.reserved > 0 && <span className="muted"> (рез.{c.reserved})</span>}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  )
}
