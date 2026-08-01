import { useEffect, useState, type FormEvent } from 'react'
import { api, type Product, type Warehouse, type Partner, type Doc, DocumentType, money } from '../api/client'

const stageLabel: Record<number, string> = {
  0: 'Чернетка',
  1: 'Резерв',
  2: 'Частково',
  3: 'Відвантажено',
  4: 'Оплачено',
  5: 'Скасовано',
}

export function InvoicesPage() {
  const [products, setProducts] = useState<Product[]>([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [partners, setPartners] = useState<Partner[]>([])
  const [docs, setDocs] = useState<Doc[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [partnerId, setPartnerId] = useState('')
  const [productId, setProductId] = useState('')
  const [qty, setQty] = useState(5)
  const [lines, setLines] = useState<{ productId: string; name: string; quantity: number; price: number }[]>([])
  const [err, setErr] = useState('')
  const [ok, setOk] = useState('')
  const [pay, setPay] = useState({ cash: 0, card: 0 })

  async function load() {
    const [p, w, pr, d] = await Promise.all([
      api<Product[]>('/api/products'),
      api<Warehouse[]>('/api/warehouse/warehouses'),
      api<Partner[]>('/api/partners?kind=1'),
      api<Doc[]>(`/api/documents?type=${DocumentType.Invoice}`),
    ])
    setProducts(p)
    setWarehouses(w)
    setPartners(pr)
    setDocs(d)
    if (w[0]) setWarehouseId(w[0].id)
    const wh = pr.find((x) => x.useWholesale) || pr[0]
    if (wh) setPartnerId(wh.id)
    if (p[0]) setProductId(p[0].id)
  }

  useEffect(() => {
    load().catch((e) => setErr(e.message))
  }, [])

  async function addLine() {
    const p = products.find((x) => x.id === productId)
    if (!p) return
    const priceRes = await api<{ price: number }>(
      `/api/products/${p.id}/price?qty=${qty}&wholesale=true&partnerId=${partnerId}`
    )
    setLines((prev) => [...prev.filter((l) => l.productId !== p.id), { productId: p.id, name: p.name, quantity: qty, price: priceRes.price }])
  }

  async function create(e: FormEvent) {
    e.preventDefault()
    setErr('')
    try {
      const doc = await api<Doc>('/api/documents', {
        method: 'POST',
        body: JSON.stringify({
          type: DocumentType.Invoice,
          warehouseId,
          partnerId,
          isWholesale: true,
          postImmediately: true,
          lines: lines.map((l) => ({ productId: l.productId, quantity: l.quantity, price: l.price })),
        }),
      })
      setOk(`Рахунок ${doc.number} зарезервовано · ${money(doc.totalAmount)}`)
      setLines([])
      await load()
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  async function ship(id: string) {
    try {
      await api(`/api/documents/invoices/${id}/ship`, { method: 'POST', body: '{}' })
      setOk('Відвантаження проведено')
      await load()
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  async function markPaid(id: string) {
    try {
      await api(`/api/documents/invoices/${id}/pay`, {
        method: 'POST',
        body: JSON.stringify({ paidCash: pay.cash, paidCard: pay.card }),
      })
      setOk('Оплату зафіксовано')
      await load()
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Рахунки (гурт)</h1>
      <p className="page-sub">Резерв → відвантаження → оплата · гуртові ціни за кількістю</p>
      {err && <div className="error-box">{err}</div>}
      {ok && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{ok}</div>}

      <form className="card" onSubmit={create} style={{ marginBottom: '1rem' }}>
        <div className="grid-2">
          <select value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
            {warehouses.map((w) => (
              <option key={w.id} value={w.id}>
                {w.name}
              </option>
            ))}
          </select>
          <select value={partnerId} onChange={(e) => setPartnerId(e.target.value)}>
            {partners.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
                {p.useWholesale ? ' · гурт' : ''}
              </option>
            ))}
          </select>
        </div>
        <div className="toolbar" style={{ marginTop: 8 }}>
          <select value={productId} onChange={(e) => setProductId(e.target.value)} style={{ flex: 2 }}>
            {products.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
          <input type="number" min={1} value={qty} onChange={(e) => setQty(Number(e.target.value))} style={{ width: 80, flex: 'none' }} />
          <button type="button" className="btn btn-ghost" onClick={addLine}>
            + з гуртовою ціною
          </button>
        </div>
        {lines.map((l) => (
          <div key={l.productId} className="muted">
            {l.name} × {l.quantity} = {l.price} ₴
          </div>
        ))}
        <button className="btn btn-success" type="submit" disabled={!lines.length} style={{ marginTop: 8 }}>
          Створити і зарезервувати
        </button>
      </form>

      <div className="toolbar">
        <input type="number" placeholder="Готівка" value={pay.cash} onChange={(e) => setPay({ ...pay, cash: Number(e.target.value) })} />
        <input type="number" placeholder="Картка/р-р" value={pay.card} onChange={(e) => setPay({ ...pay, card: Number(e.target.value) })} />
      </div>

      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th>Номер</th>
              <th>Клієнт</th>
              <th>Сума</th>
              <th>Етап</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {docs.map((d) => (
              <tr key={d.id}>
                <td>{d.number}</td>
                <td>{d.partnerName}</td>
                <td>{money(d.totalAmount)}</td>
                <td>{stageLabel[d.invoiceStage ?? 0] || d.invoiceStage}</td>
                <td style={{ display: 'flex', gap: 4 }}>
                  {(d.invoiceStage === 1 || d.invoiceStage === 2) && (
                    <button className="btn btn-primary" type="button" onClick={() => ship(d.id)}>
                      Відвантажити
                    </button>
                  )}
                  {d.invoiceStage !== 4 && (
                    <button className="btn btn-ghost" type="button" onClick={() => markPaid(d.id)}>
                      Оплата
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}
