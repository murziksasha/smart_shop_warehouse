import { useEffect, useState, type FormEvent } from 'react'
import { api, type Product, type Warehouse, type Partner, type Doc, DocumentType, money } from '../api/client'

export type LineDraft = {
  productId: string
  name: string
  quantity: number
  price: number
  purchasePrice: number
  discountPercent?: number
}

type Props = {
  title: string
  subtitle: string
  documentType: number
  partnerKind?: number
  showPartner?: boolean
  showPrices?: 'purchase' | 'retail' | 'newRetail'
  allowZeroQty?: boolean
  qtyLabel?: string
  priceLabel?: string
  submitLabel?: string
  onDone?: (doc: Doc) => void
}

export function DocumentWizard({
  title,
  subtitle,
  documentType,
  partnerKind,
  showPartner = true,
  showPrices = 'retail',
  allowZeroQty = false,
  qtyLabel = 'К-сть',
  priceLabel = 'Ціна',
  submitLabel = 'Провести',
  onDone,
}: Props) {
  const [products, setProducts] = useState<Product[]>([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [partners, setPartners] = useState<Partner[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [partnerId, setPartnerId] = useState('')
  const [productId, setProductId] = useState('')
  const [qty, setQty] = useState(1)
  const [price, setPrice] = useState(0)
  const [lines, setLines] = useState<LineDraft[]>([])
  const [error, setError] = useState('')
  const [ok, setOk] = useState('')
  const [docs, setDocs] = useState<Doc[]>([])

  useEffect(() => {
    const load = async () => {
      const [p, w, d] = await Promise.all([
        api<Product[]>('/api/products'),
        api<Warehouse[]>('/api/warehouse/warehouses'),
        api<Doc[]>(`/api/documents?type=${documentType}`),
      ])
      setProducts(p)
      setWarehouses(w)
      setDocs(d)
      if (w[0]) setWarehouseId(w[0].id)
      if (p[0]) {
        setProductId(p[0].id)
        setPrice(showPrices === 'purchase' ? p[0].purchasePrice : p[0].retailPrice)
      }
      if (showPartner && partnerKind != null) {
        const s = await api<Partner[]>(`/api/partners?kind=${partnerKind}`)
        setPartners(s)
        if (s[0]) setPartnerId(s[0].id)
      } else if (showPartner) {
        const s = await api<Partner[]>('/api/partners')
        setPartners(s)
      }
    }
    load().catch((e) => setError(e.message))
  }, [documentType, partnerKind, showPartner, showPrices])

  function onPickProduct(id: string) {
    setProductId(id)
    const p = products.find((x) => x.id === id)
    if (!p) return
    setPrice(showPrices === 'purchase' ? p.purchasePrice : p.retailPrice)
  }

  function addLine() {
    const p = products.find((x) => x.id === productId)
    if (!p) return
    if (!allowZeroQty && qty <= 0) return
    setLines((prev) => {
      const existing = prev.find((l) => l.productId === p.id)
      if (existing && documentType !== DocumentType.Revaluation) {
        return prev.map((l) =>
          l.productId === p.id ? { ...l, quantity: l.quantity + qty, price, purchasePrice: p.purchasePrice } : l
        )
      }
      return [
        ...prev.filter((l) => !(documentType === DocumentType.Revaluation && l.productId === p.id)),
        {
          productId: p.id,
          name: p.name,
          quantity: documentType === DocumentType.Revaluation ? 1 : qty,
          price,
          purchasePrice: p.purchasePrice,
        },
      ]
    })
  }

  async function submit(e: FormEvent) {
    e.preventDefault()
    setError('')
    setOk('')
    try {
      const doc = await api<Doc>('/api/documents', {
        method: 'POST',
        body: JSON.stringify({
          type: documentType,
          warehouseId,
          partnerId: partnerId || null,
          relatedDocumentId: null,
          comment: title,
          postImmediately: true,
          lines: lines.map((l) => ({
            productId: l.productId,
            quantity: l.quantity,
            price: l.price,
            purchasePrice: l.purchasePrice,
            discountPercent: l.discountPercent || 0,
          })),
        }),
      })
      setOk(`${doc.number} проведено · ${money(doc.totalAmount)}`)
      setLines([])
      setDocs(await api<Doc[]>(`/api/documents?type=${documentType}`))
      onDone?.(doc)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">{title}</h1>
      <p className="page-sub">{subtitle}</p>
      {error && <div className="error-box">{error}</div>}
      {ok && (
        <div className="card" style={{ borderColor: 'rgba(34,197,94,0.4)', marginBottom: '1rem' }}>
          {ok}
        </div>
      )}

      <form className="card" onSubmit={submit} style={{ marginBottom: '1.25rem' }}>
        <div className="grid-2">
          <label className="field">
            <span className="muted">Склад</span>
            <select value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name}
                </option>
              ))}
            </select>
          </label>
          {showPartner && (
            <label className="field">
              <span className="muted">Партнер</span>
              <select value={partnerId} onChange={(e) => setPartnerId(e.target.value)}>
                <option value="">—</option>
                {partners.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.name}
                  </option>
                ))}
              </select>
            </label>
          )}
        </div>

        <div className="toolbar" style={{ marginTop: '1rem' }}>
          <select value={productId} onChange={(e) => onPickProduct(e.target.value)} style={{ flex: 2 }}>
            {products.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
          {documentType !== DocumentType.Revaluation && (
            <input
              type="number"
              min={allowZeroQty ? 0 : 0.001}
              step={1}
              value={qty}
              onChange={(e) => setQty(Number(e.target.value))}
              style={{ width: 90, minWidth: 90, flex: 'none' }}
              title={qtyLabel}
            />
          )}
          <input
            type="number"
            step={0.01}
            value={price}
            onChange={(e) => setPrice(Number(e.target.value))}
            style={{ width: 110, minWidth: 110, flex: 'none' }}
            title={priceLabel}
          />
          <button className="btn btn-ghost" type="button" onClick={addLine}>
            Додати
          </button>
        </div>

        {lines.length > 0 && (
          <table style={{ marginTop: '0.5rem' }}>
            <thead>
              <tr>
                <th>Товар</th>
                <th>{qtyLabel}</th>
                <th>{priceLabel}</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {lines.map((l) => (
                <tr key={l.productId}>
                  <td>{l.name}</td>
                  <td>
                    <input
                      type="number"
                      style={{ width: 90 }}
                      value={l.quantity}
                      disabled={documentType === DocumentType.Revaluation}
                      onChange={(e) =>
                        setLines((prev) =>
                          prev.map((x) =>
                            x.productId === l.productId ? { ...x, quantity: Number(e.target.value) } : x
                          )
                        )
                      }
                    />
                  </td>
                  <td>
                    <input
                      type="number"
                      style={{ width: 100 }}
                      value={l.price}
                      onChange={(e) =>
                        setLines((prev) =>
                          prev.map((x) =>
                            x.productId === l.productId ? { ...x, price: Number(e.target.value) } : x
                          )
                        )
                      }
                    />
                  </td>
                  <td>
                    <button
                      type="button"
                      className="btn btn-ghost"
                      onClick={() => setLines((prev) => prev.filter((x) => x.productId !== l.productId))}
                    >
                      ✕
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}

        <div style={{ marginTop: '1rem' }}>
          <button className="btn btn-success" type="submit" disabled={lines.length === 0}>
            {submitLabel}
          </button>
        </div>
      </form>

      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th>Номер</th>
              <th>Дата</th>
              <th>Партнер</th>
              <th>Сума</th>
              <th>Статус</th>
            </tr>
          </thead>
          <tbody>
            {docs.map((d) => (
              <tr key={d.id}>
                <td>{d.number}</td>
                <td>{new Date(d.documentDate).toLocaleString('uk-UA')}</td>
                <td>{d.partnerName || '—'}</td>
                <td>{d.totalAmount.toFixed(2)}</td>
                <td>
                  <span className={d.status === 1 ? 'badge badge-ok' : 'badge badge-draft'}>
                    {d.status === 1 ? 'Проведено' : 'Чернетка'}
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}
