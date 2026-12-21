import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react'
import {
  api,
  type Product,
  type Warehouse,
  type Partner,
  type Doc,
  DocumentType,
  money,
  formatDateTime,
} from '../api/client'
import { DataTable, type DataColumn } from '../components/DataTable'
import { useToast } from '../store/toast'
import { PageSkeleton } from '../components/Skeleton'
import { confirmDialog } from '../components/ConfirmDialog'
import '../components/DocumentWizard.css'

const stageLabel: Record<number, string> = {
  0: 'Чернетка',
  1: 'Резерв',
  2: 'Частково',
  3: 'Відвантажено',
  4: 'Оплачено',
  5: 'Скасовано',
}

type LineDraft = { productId: string; name: string; barcode?: string; quantity: number; price: number }

export function InvoicesPage() {
  const toast = useToast()
  const [products, setProducts] = useState<Product[]>([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [partners, setPartners] = useState<Partner[]>([])
  const [docs, setDocs] = useState<Doc[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [partnerId, setPartnerId] = useState('')
  const [productId, setProductId] = useState('')
  const [scan, setScan] = useState('')
  const [qty, setQty] = useState(5)
  const [lines, setLines] = useState<LineDraft[]>([])
  const [err, setErr] = useState('')
  const [ok, setOk] = useState('')
  const [pay, setPay] = useState({ cash: 0, card: 0 })
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)

  const load = useCallback(async () => {
    setLoading(true)
    setErr('')
    try {
      const [p, w, pr, d] = await Promise.all([
        api<Product[]>('/api/products?take=500'),
        api<Warehouse[]>('/api/warehouse/warehouses'),
        api<Partner[]>('/api/partners?kind=1'),
        api<Doc[]>(`/api/documents?type=${DocumentType.Invoice}&take=50`),
      ])
      setProducts(p)
      setWarehouses(w)
      setPartners(pr)
      setDocs(d)
      if (!warehouseId && w[0]) setWarehouseId(w[0].id)
      if (!partnerId) {
        const wh = pr.find((x) => x.useWholesale) || pr[0]
        if (wh) setPartnerId(wh.id)
      }
      if (!productId && p[0]) setProductId(p[0].id)
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    } finally {
      setLoading(false)
    }
  }, [warehouseId, partnerId, productId])

  useEffect(() => {
    void load()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const total = useMemo(() => lines.reduce((s, l) => s + l.quantity * l.price, 0), [lines])

  async function resolvePrice(p: Product, quantity: number) {
    if (partnerId) {
      try {
        const priceRes = await api<{ price: number }>(
          `/api/products/${p.id}/price?qty=${quantity}&wholesale=true&partnerId=${partnerId}`,
        )
        return priceRes.price
      } catch {
        /* fallthrough */
      }
    }
    return p.wholesalePrice ?? p.retailPrice
  }

  async function addProduct(p: Product, quantity = qty) {
    const price = await resolvePrice(p, quantity)
    setLines((prev) => {
      const ex = prev.find((l) => l.productId === p.id)
      if (ex) {
        const newQty = ex.quantity + quantity
        return prev.map((l) =>
          l.productId === p.id ? { ...l, quantity: newQty, price } : l,
        )
      }
      return [...prev, { productId: p.id, name: p.name, barcode: p.barcode, quantity, price }]
    })
    toast.info(p.name, `×${quantity} @ ${price}`)
  }

  async function addLine() {
    const p = products.find((x) => x.id === productId)
    if (!p) return
    await addProduct(p, qty)
  }

  async function onScan() {
    const code = scan.trim()
    if (!code) return
    setErr('')
    try {
      let p: Product | undefined
      try {
        p = await api<Product>(`/api/products/by-barcode/${encodeURIComponent(code)}`)
      } catch {
        const list = await api<Product[]>(`/api/products?q=${encodeURIComponent(code)}`)
        p = list[0]
      }
      if (!p) throw new Error('Товар не знайдено')
      await addProduct(p, 1)
      setProductId(p.id)
      setScan('')
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function create(e: FormEvent) {
    e.preventDefault()
    if (!lines.length) return
    if (!partnerId) {
      setErr('Оберіть клієнта')
      return
    }
    setErr('')
    setBusy(true)
    try {
      const doc = await api<Doc>('/api/documents', {
        method: 'POST',
        body: JSON.stringify({
          type: DocumentType.Invoice,
          warehouseId,
          partnerId,
          isWholesale: true,
          postImmediately: true,
          lines: lines.map((l) => ({
            productId: l.productId,
            quantity: l.quantity,
            price: l.price,
          })),
        }),
      })
      setOk(`Рахунок ${doc.number} зарезервовано · ${money(doc.totalAmount)}`)
      toast.success('Рахунок створено', doc.number)
      setLines([])
      await load()
    } catch (ex) {
      const m = ex instanceof Error ? ex.message : 'Помилка'
      setErr(m)
      toast.error('Рахунок', m)
    } finally {
      setBusy(false)
    }
  }

  async function ship(id: string, number: string) {
    const okConfirm = await confirmDialog({
      title: `Відвантажити ${number}?`,
      body: 'Списання зі складу зарезервованих позицій.',
      confirmLabel: 'Відвантажити',
    })
    if (!okConfirm) return
    try {
      await api(`/api/documents/invoices/${id}/ship`, { method: 'POST', body: '{}' })
      toast.success('Відвантаження проведено')
      setOk('Відвантаження проведено')
      await load()
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  async function markPaid(id: string, number: string) {
    try {
      await api(`/api/documents/invoices/${id}/pay`, {
        method: 'POST',
        body: JSON.stringify({ paidCash: pay.cash, paidCard: pay.card }),
      })
      toast.success('Оплату зафіксовано', number)
      setOk('Оплату зафіксовано')
      await load()
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  const columns = useMemo<DataColumn<Doc>[]>(
    () => [
      {
        id: 'number',
        label: 'Номер',
        sortValue: (d) => d.number,
        render: (d) => <strong>{d.number}</strong>,
      },
      {
        id: 'date',
        label: 'Дата',
        sortValue: (d) => d.documentDate,
        render: (d) => formatDateTime(d.documentDate),
      },
      {
        id: 'partner',
        label: 'Клієнт',
        sortValue: (d) => d.partnerName || '',
        render: (d) => d.partnerName || '—',
      },
      {
        id: 'sum',
        label: 'Сума',
        align: 'right',
        sortValue: (d) => d.totalAmount,
        render: (d) => money(d.totalAmount),
      },
      {
        id: 'stage',
        label: 'Етап',
        sortValue: (d) => d.invoiceStage ?? 0,
        render: (d) => (
          <span className={d.invoiceStage === 4 ? 'badge badge-ok' : 'badge badge-draft'}>
            {stageLabel[d.invoiceStage ?? 0] || d.invoiceStage}
          </span>
        ),
      },
      {
        id: 'actions',
        label: '',
        sortable: false,
        render: (d) => (
          <div className="toolbar" style={{ margin: 0, gap: 4 }}>
            {(d.invoiceStage === 1 || d.invoiceStage === 2) && (
              <button
                className="btn btn-primary"
                type="button"
                data-testid={`invoice-ship-${d.id}`}
                onClick={() => void ship(d.id, d.number)}
              >
                Відвантажити
              </button>
            )}
            {d.invoiceStage !== 4 && d.invoiceStage !== 5 && (
              <button
                className="btn btn-ghost"
                type="button"
                data-testid={`invoice-pay-${d.id}`}
                onClick={() => void markPaid(d.id, d.number)}
              >
                Оплата
              </button>
            )}
          </div>
        ),
      },
    ],
    [pay.cash, pay.card],
  )

  if (loading && !docs.length) return <PageSkeleton rows={5} />

  return (
    <div className="doc-wizard">
      <h1 className="page-title">Рахунки (гурт)</h1>
      <p className="page-sub">Резерв → відвантаження → оплата · гуртові ціни · скан</p>
      {err && (
        <div className="error-box" role="alert">
          {err}
        </div>
      )}
      {ok && (
        <div className="card doc-ok" style={{ marginBottom: '1rem' }}>
          {ok}
        </div>
      )}

      <form className="card doc-form" onSubmit={create} data-testid="invoice-form">
        <div className="grid-2">
          <label className="field">
            <span className="muted">Склад</span>
            <select
              value={warehouseId}
              onChange={(e) => setWarehouseId(e.target.value)}
              data-testid="invoice-warehouse"
            >
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name}
                </option>
              ))}
            </select>
          </label>
          <label className="field">
            <span className="muted">Клієнт</span>
            <select
              value={partnerId}
              onChange={(e) => setPartnerId(e.target.value)}
              data-testid="invoice-partner"
            >
              {partners.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                  {p.useWholesale ? ' · гурт' : ''}
                </option>
              ))}
            </select>
          </label>
        </div>

        <div className="doc-scan-row">
          <input
            className="doc-scan-input"
            value={scan}
            onChange={(e) => setScan(e.target.value)}
            placeholder="Штрихкод / пошук + Enter"
            data-testid="invoice-scan"
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault()
                void onScan()
              }
            }}
          />
          <button className="btn btn-ghost" type="button" onClick={() => void onScan()}>
            Скан
          </button>
        </div>

        <div className="toolbar" style={{ marginTop: 8 }}>
          <select
            value={productId}
            onChange={(e) => setProductId(e.target.value)}
            style={{ flex: 2 }}
            data-testid="invoice-product"
          >
            {products.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
          <input
            type="number"
            min={1}
            value={qty}
            onChange={(e) => setQty(Number(e.target.value))}
            style={{ width: 80, flex: 'none' }}
            data-testid="invoice-qty"
          />
          <button type="button" className="btn btn-ghost" onClick={() => void addLine()} data-testid="invoice-add">
            + з гуртовою ціною
          </button>
        </div>

        {lines.length > 0 && (
          <div className="doc-lines-wrap" style={{ marginTop: 8 }}>
            <table className="doc-lines">
              <thead>
                <tr>
                  <th>Товар</th>
                  <th>К-сть</th>
                  <th>Ціна</th>
                  <th>Сума</th>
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
                        style={{ width: 80 }}
                        value={l.quantity}
                        onChange={(e) =>
                          setLines((prev) =>
                            prev.map((x) =>
                              x.productId === l.productId
                                ? { ...x, quantity: Number(e.target.value) }
                                : x,
                            ),
                          )
                        }
                      />
                    </td>
                    <td>{l.price.toFixed(2)}</td>
                    <td>{money(l.quantity * l.price)}</td>
                    <td>
                      <button
                        type="button"
                        className="btn btn-ghost"
                        onClick={() => setLines((p) => p.filter((x) => x.productId !== l.productId))}
                      >
                        ✕
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <div className="doc-footer">
          <div className="doc-total">
            <span className="muted">Разом</span>
            <strong data-testid="invoice-total">{money(total)}</strong>
            <span className="muted">· {lines.length} поз.</span>
          </div>
          <button
            className="btn btn-success"
            type="submit"
            disabled={!lines.length || busy}
            data-testid="invoice-submit"
          >
            {busy ? '…' : 'Створити і зарезервувати'}
          </button>
        </div>
      </form>

      <div className="toolbar">
        <input
          type="number"
          placeholder="Готівка (оплата)"
          value={pay.cash}
          onChange={(e) => setPay({ ...pay, cash: Number(e.target.value) })}
          data-testid="invoice-pay-cash"
        />
        <input
          type="number"
          placeholder="Картка / р-р"
          value={pay.card}
          onChange={(e) => setPay({ ...pay, card: Number(e.target.value) })}
          data-testid="invoice-pay-card"
        />
      </div>

      <DataTable
        rows={docs}
        rowKey={(d) => d.id}
        storageKey="invoices"
        loading={loading}
        emptyText="Рахунків ще немає"
        maxHeight="min(50vh, 480px)"
        columns={columns}
      />
    </div>
  )
}
