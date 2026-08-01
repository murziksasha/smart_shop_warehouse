import { useEffect, useState, type FormEvent } from 'react'
import { api, type Product, type Warehouse, type Doc, DocumentType } from '../api/client'

export function AssemblyPage() {
  const [products, setProducts] = useState<Product[]>([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [docs, setDocs] = useState<Doc[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [productId, setProductId] = useState('')
  const [qty, setQty] = useState(1)
  const [bom, setBom] = useState<{ name: string; quantity: number }[]>([])
  const [err, setErr] = useState('')
  const [ok, setOk] = useState('')

  useEffect(() => {
    Promise.all([
      api<Product[]>('/api/products'),
      api<Warehouse[]>('/api/warehouse/warehouses'),
      api<Doc[]>(`/api/documents?type=${DocumentType.Assembly}`),
    ]).then(([p, w, d]) => {
      setProducts(p)
      setWarehouses(w)
      setDocs(d)
      if (w[0]) setWarehouseId(w[0].id)
      const set = p.find((x) => x.article === 'SET-001') || p[0]
      if (set) {
        setProductId(set.id)
        loadBom(set.id)
      }
    })
  }, [])

  async function loadBom(id: string) {
    const items = await api<{ name: string; quantity: number }[]>(`/api/products/${id}/bom`)
    setBom(items)
  }

  async function assemble(e: FormEvent) {
    e.preventDefault()
    setErr('')
    try {
      const doc = await api<Doc>('/api/documents', {
        method: 'POST',
        body: JSON.stringify({
          type: DocumentType.Assembly,
          warehouseId,
          postImmediately: true,
          lines: [{ productId, quantity: qty, price: 0 }],
        }),
      })
      setOk(`Комплектація ${doc.number}`)
      setDocs(await api(`/api/documents?type=${DocumentType.Assembly}`))
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Комплектація</h1>
      <p className="page-sub">Списання компонентів BOM → прихід готового виробу</p>
      {err && <div className="error-box">{err}</div>}
      {ok && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{ok}</div>}

      <form className="card" onSubmit={assemble}>
        <div className="grid-2">
          <select value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
            {warehouses.map((w) => (
              <option key={w.id} value={w.id}>
                {w.name}
              </option>
            ))}
          </select>
          <select
            value={productId}
            onChange={(e) => {
              setProductId(e.target.value)
              loadBom(e.target.value)
            }}
          >
            {products.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
        </div>
        <div className="toolbar" style={{ marginTop: 8 }}>
          <input type="number" min={1} value={qty} onChange={(e) => setQty(Number(e.target.value))} style={{ width: 100 }} />
          <button className="btn btn-success" type="submit">
            Зібрати
          </button>
        </div>
        <div style={{ marginTop: 12 }}>
          <strong>Склад комплекту (BOM):</strong>
          {bom.length === 0 ? (
            <div className="muted">Немає специфікації — додайте через API BOM</div>
          ) : (
            <ul>
              {bom.map((b, i) => (
                <li key={i}>
                  {b.name} × {b.quantity * qty}
                </li>
              ))}
            </ul>
          )}
        </div>
      </form>

      <div className="card" style={{ padding: 0, marginTop: '1rem' }}>
        <table>
          <thead>
            <tr>
              <th>Номер</th>
              <th>Дата</th>
              <th>Статус</th>
            </tr>
          </thead>
          <tbody>
            {docs.map((d) => (
              <tr key={d.id}>
                <td>{d.number}</td>
                <td>{new Date(d.documentDate).toLocaleString('uk-UA')}</td>
                <td>
                  <span className="badge badge-ok">OK</span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}
