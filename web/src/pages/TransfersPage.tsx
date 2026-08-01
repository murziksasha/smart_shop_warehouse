import { useEffect, useState, type FormEvent } from 'react'
import { api, type Product, type Warehouse, type Doc, DocumentType } from '../api/client'

export function TransfersPage() {
  const [products, setProducts] = useState<Product[]>([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [fromId, setFromId] = useState('')
  const [toId, setToId] = useState('')
  const [productId, setProductId] = useState('')
  const [qty, setQty] = useState(1)
  const [lines, setLines] = useState<{ productId: string; name: string; quantity: number }[]>([])
  const [docs, setDocs] = useState<Doc[]>([])
  const [err, setErr] = useState('')
  const [ok, setOk] = useState('')

  useEffect(() => {
    Promise.all([
      api<Product[]>('/api/products'),
      api<Warehouse[]>('/api/warehouse/warehouses'),
      api<Doc[]>(`/api/documents?type=${DocumentType.Transfer}`),
    ]).then(([p, w, d]) => {
      setProducts(p)
      setWarehouses(w)
      setDocs(d)
      if (w[0]) setFromId(w[0].id)
      if (w[1]) setToId(w[1].id)
      else if (w[0]) setToId(w[0].id)
      if (p[0]) setProductId(p[0].id)
    })
  }, [])

  function addLine() {
    const p = products.find((x) => x.id === productId)
    if (!p) return
    setLines((prev) => {
      const ex = prev.find((l) => l.productId === p.id)
      if (ex) return prev.map((l) => (l.productId === p.id ? { ...l, quantity: l.quantity + qty } : l))
      return [...prev, { productId: p.id, name: p.name, quantity: qty }]
    })
  }

  async function submit(e: FormEvent) {
    e.preventDefault()
    setErr('')
    setOk('')
    try {
      const doc = await api<Doc>('/api/documents', {
        method: 'POST',
        body: JSON.stringify({
          type: DocumentType.Transfer,
          warehouseId: fromId,
          targetWarehouseId: toId,
          postImmediately: true,
          lines: lines.map((l) => ({ productId: l.productId, quantity: l.quantity, price: 0, purchasePrice: 0 })),
        }),
      })
      setOk(`Переміщення ${doc.number} проведено`)
      setLines([])
      setDocs(await api(`/api/documents?type=${DocumentType.Transfer}`))
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Внутрішнє переміщення</h1>
      <p className="page-sub">Передача товару між складами мережі</p>
      {err && <div className="error-box">{err}</div>}
      {ok && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{ok}</div>}

      <form className="card" onSubmit={submit} style={{ marginBottom: '1rem' }}>
        <div className="grid-2">
          <label className="field">
            <span className="muted">Зі складу</span>
            <select value={fromId} onChange={(e) => setFromId(e.target.value)}>
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name} ({w.accountingCenterName})
                </option>
              ))}
            </select>
          </label>
          <label className="field">
            <span className="muted">На склад</span>
            <select value={toId} onChange={(e) => setToId(e.target.value)}>
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name} ({w.accountingCenterName})
                </option>
              ))}
            </select>
          </label>
        </div>
        <div className="toolbar" style={{ marginTop: '1rem' }}>
          <select value={productId} onChange={(e) => setProductId(e.target.value)} style={{ flex: 2 }}>
            {products.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
          <input type="number" min={0.001} value={qty} onChange={(e) => setQty(Number(e.target.value))} style={{ width: 90, flex: 'none' }} />
          <button type="button" className="btn btn-ghost" onClick={addLine}>
            Додати
          </button>
        </div>
        {lines.length > 0 && (
          <table style={{ marginTop: 8 }}>
            <tbody>
              {lines.map((l) => (
                <tr key={l.productId}>
                  <td>{l.name}</td>
                  <td>{l.quantity}</td>
                  <td>
                    <button type="button" className="btn btn-ghost" onClick={() => setLines((p) => p.filter((x) => x.productId !== l.productId))}>
                      ✕
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        <button className="btn btn-success" type="submit" disabled={lines.length === 0} style={{ marginTop: 12 }}>
          Провести переміщення
        </button>
      </form>

      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th>Номер</th>
              <th>Дата</th>
              <th>З</th>
              <th>На</th>
              <th>Статус</th>
            </tr>
          </thead>
          <tbody>
            {docs.map((d) => (
              <tr key={d.id}>
                <td>{d.number}</td>
                <td>{new Date(d.documentDate).toLocaleString('uk-UA')}</td>
                <td>{d.warehouseName || '—'}</td>
                <td>{d.targetWarehouseName || '—'}</td>
                <td>
                  <span className="badge badge-ok">Проведено</span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}
