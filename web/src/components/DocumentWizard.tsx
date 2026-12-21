import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react'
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
import { useToast } from '../store/toast'
import { PageSkeleton } from './Skeleton'
import { PageHeader } from './PageHeader'
import { Combobox } from './Combobox'
import { EmptyState } from './EmptyState'
import { confirmDialog } from './ConfirmDialog'
import './DocumentWizard.css'

export type LineDraft = {
  productId: string
  name: string
  barcode?: string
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
  /** Transfer: second warehouse picker */
  showTargetWarehouse?: boolean
  /** Invoice: resolve wholesale price via API */
  isWholesale?: boolean
  requirePartner?: boolean
  showPrices?: 'purchase' | 'retail' | 'newRetail' | 'none'
  allowZeroQty?: boolean
  qtyLabel?: string
  priceLabel?: string
  submitLabel?: string
  testIdPrefix?: string
  onDone?: (doc: Doc) => void
}

export function DocumentWizard({
  title,
  subtitle,
  documentType,
  partnerKind,
  showPartner = true,
  showTargetWarehouse = false,
  isWholesale = false,
  requirePartner = false,
  showPrices = 'retail',
  allowZeroQty = false,
  qtyLabel = 'К-сть',
  priceLabel = 'Ціна',
  submitLabel = 'Провести',
  testIdPrefix = 'doc',
  onDone,
}: Props) {
  const toast = useToast()
  const scanRef = useRef<HTMLInputElement>(null)
  const [products, setProducts] = useState<Product[]>([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [partners, setPartners] = useState<Partner[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [targetWarehouseId, setTargetWarehouseId] = useState('')
  const [partnerId, setPartnerId] = useState('')
  const [productId, setProductId] = useState('')
  const [scan, setScan] = useState('')
  const [qty, setQty] = useState(1)
  const [price, setPrice] = useState(0)
  const [lines, setLines] = useState<LineDraft[]>([])
  const [error, setError] = useState('')
  const [ok, setOk] = useState('')
  const [docs, setDocs] = useState<Doc[]>([])
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const draftKey = `sft_doc_draft_${documentType}_${testIdPrefix}`

  // Restore draft
  useEffect(() => {
    try {
      const raw = localStorage.getItem(draftKey)
      if (!raw) return
      const d = JSON.parse(raw) as { lines?: LineDraft[]; warehouseId?: string; partnerId?: string; targetWarehouseId?: string }
      if (d.lines?.length) setLines(d.lines)
      if (d.warehouseId) setWarehouseId(d.warehouseId)
      if (d.partnerId) setPartnerId(d.partnerId)
      if (d.targetWarehouseId) setTargetWarehouseId(d.targetWarehouseId)
    } catch {
      /* ignore */
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [draftKey])

  // Autosave draft
  useEffect(() => {
    if (loading) return
    if (lines.length === 0) {
      localStorage.removeItem(draftKey)
      return
    }
    localStorage.setItem(
      draftKey,
      JSON.stringify({ lines, warehouseId, partnerId, targetWarehouseId, at: Date.now() }),
    )
  }, [lines, warehouseId, partnerId, targetWarehouseId, draftKey, loading])

  // Undo last line (Ctrl+Z)
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') {
        const tag = (document.activeElement as HTMLElement)?.tagName
        if (tag === 'INPUT' || tag === 'TEXTAREA') return
        e.preventDefault()
        setLines((prev) => prev.slice(0, -1))
        toast.info('Скасовано останній рядок')
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [toast])

  useEffect(() => {
    const load = async () => {
      setLoading(true)
      setError('')
      try {
        const [p, w, d] = await Promise.all([
          api<Product[]>('/api/products?take=80'),
          api<Warehouse[]>('/api/warehouse/warehouses'),
          api<Doc[]>(`/api/documents?type=${documentType}&take=30`),
        ])
        setProducts(p)
        setWarehouses(w)
        setDocs(d)
        if (w[0]) setWarehouseId(w[0].id)
        if (w[1]) setTargetWarehouseId(w[1].id)
        else if (w[0]) setTargetWarehouseId(w[0].id)
        if (p[0]) {
          setProductId(p[0].id)
          if (showPrices !== 'none') {
            setPrice(showPrices === 'purchase' ? p[0].purchasePrice : p[0].retailPrice)
          }
        }
        if (showPartner && partnerKind != null) {
          const s = await api<Partner[]>(`/api/partners?kind=${partnerKind}`)
          setPartners(s)
          if (s[0]) setPartnerId(s[0].id)
        } else if (showPartner) {
          const s = await api<Partner[]>('/api/partners')
          setPartners(s)
        }
      } catch (e) {
        setError(e instanceof Error ? e.message : 'Помилка завантаження')
      } finally {
        setLoading(false)
      }
    }
    void load()
  }, [documentType, partnerKind, showPartner, showPrices])

  const total = useMemo(
    () =>
      lines.reduce((s, l) => {
        const disc = (l.discountPercent || 0) / 100
        return s + l.quantity * l.price * (1 - disc)
      }, 0),
    [lines],
  )

  function onPickProduct(id: string) {
    setProductId(id)
    const p = products.find((x) => x.id === id)
    if (!p || showPrices === 'none') return
    setPrice(showPrices === 'purchase' ? p.purchasePrice : p.retailPrice)
  }

  function addProduct(p: Product, quantity = qty, unitPrice?: number) {
    if (!allowZeroQty && quantity <= 0) return
    const linePrice =
      unitPrice ??
      (showPrices === 'none' || showPrices === 'purchase'
        ? showPrices === 'none'
          ? 0
          : p.purchasePrice
        : p.retailPrice)
    setLines((prev) => {
      const existing = prev.find((l) => l.productId === p.id)
      if (existing && documentType !== DocumentType.Revaluation) {
        return prev.map((l) =>
          l.productId === p.id
            ? {
                ...l,
                quantity: l.quantity + quantity,
                price: linePrice,
                purchasePrice: p.purchasePrice,
              }
            : l,
        )
      }
      return [
        ...prev.filter((l) => !(documentType === DocumentType.Revaluation && l.productId === p.id)),
        {
          productId: p.id,
          name: p.name,
          barcode: p.barcode,
          quantity: documentType === DocumentType.Revaluation ? 1 : quantity,
          price: linePrice,
          purchasePrice: p.purchasePrice,
        },
      ]
    })
    toast.info(p.name, `+${quantity}`)
  }

  async function addLineForProduct(p: Product, quantity = qty) {
    if (isWholesale && partnerId) {
      try {
        const priceRes = await api<{ price: number }>(
          `/api/products/${p.id}/price?qty=${quantity}&wholesale=true&partnerId=${partnerId}`,
        )
        addProduct(p, quantity, priceRes.price)
        setPrice(priceRes.price)
        return
      } catch {
        /* fall through */
      }
    }
    addProduct(p, quantity, showPrices === 'none' ? 0 : price)
  }

  async function addLine() {
    const p = products.find((x) => x.id === productId)
    if (!p) return
    await addLineForProduct(p, qty)
  }

  async function onScanSubmit(e: FormEvent) {
    e.preventDefault()
    const code = scan.trim()
    if (!code) return
    setError('')
    try {
      let p: Product | undefined
      try {
        p = await api<Product>(`/api/products/by-barcode/${encodeURIComponent(code)}`)
      } catch {
        p = products.find(
          (x) =>
            x.barcode === code ||
            x.article === code ||
            x.name.toLowerCase().includes(code.toLowerCase()),
        )
        if (!p) {
          const list = await api<Product[]>(`/api/products?q=${encodeURIComponent(code)}`)
          p = list[0]
        }
      }
      if (!p) throw new Error('Товар не знайдено')
      if (isWholesale && partnerId) {
        await addLineForProduct(p, 1)
      } else {
        addProduct(p, 1)
      }
      setProductId(p.id)
      if (showPrices !== 'none') {
        setPrice(showPrices === 'purchase' ? p.purchasePrice : p.retailPrice)
      }
      setScan('')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    }
    scanRef.current?.focus()
  }

  async function saveDocument(postImmediately: boolean) {
    if (lines.length === 0) return
    if (showTargetWarehouse && fromIdEqualsTo()) {
      setError('Склади відправлення і призначення мають відрізнятися')
      return
    }
    if (requirePartner && !partnerId) {
      setError('Оберіть партнера')
      return
    }
    setError('')
    setOk('')
    setBusy(true)
    try {
      const doc = await api<Doc>('/api/documents', {
        method: 'POST',
        body: JSON.stringify({
          type: documentType,
          warehouseId,
          targetWarehouseId: showTargetWarehouse ? targetWarehouseId : null,
          partnerId: partnerId || null,
          relatedDocumentId: null,
          isWholesale: isWholesale || undefined,
          comment: title,
          postImmediately,
          lines: lines.map((l) => ({
            productId: l.productId,
            quantity: l.quantity,
            price: l.price,
            purchasePrice: l.purchasePrice,
            discountPercent: l.discountPercent || 0,
          })),
        }),
      })
      if (postImmediately) {
        const msg =
          documentType === DocumentType.Transfer
            ? `Переміщення ${doc.number} проведено`
            : documentType === DocumentType.Invoice
              ? `Рахунок ${doc.number} · ${money(doc.totalAmount)}`
              : `${doc.number} проведено · ${money(doc.totalAmount)}`
        setOk(msg)
        toast.success('Документ проведено', doc.number)
        setLines([])
        localStorage.removeItem(draftKey)
        onDone?.(doc)
      } else {
        setOk(`Чернетка ${doc.number} збережена на сервері`)
        toast.success('Чернетка', doc.number)
        localStorage.removeItem(draftKey)
      }
      setDocs(await api<Doc[]>(`/api/documents?type=${documentType}&take=30`))
    } catch (err) {
      const m = err instanceof Error ? err.message : 'Помилка'
      setError(m)
      toast.error(postImmediately ? 'Не вдалося провести' : 'Не вдалося зберегти', m)
    } finally {
      setBusy(false)
    }
  }

  async function submit(e: FormEvent) {
    e.preventDefault()
    await saveDocument(true)
  }

  function fromIdEqualsTo() {
    return warehouseId && targetWarehouseId && warehouseId === targetWarehouseId
  }

  if (loading) return <PageSkeleton rows={4} />

  const productOptions = products.map((p) => ({
    value: p.id,
    label: p.name,
    subtitle: [p.barcode, p.article].filter(Boolean).join(' · ') || undefined,
    keywords: `${p.barcode || ''} ${p.article || ''}`,
  }))
  const partnerOptions = partners.map((s) => ({
    value: s.id,
    label: s.name,
    subtitle: s.useWholesale ? 'гурт' : undefined,
  }))
  const whOptions = warehouses.map((w) => ({
    value: w.id,
    label: w.name,
    subtitle: w.accountingCenterName || undefined,
  }))

  return (
    <div className="doc-wizard" data-testid={`${testIdPrefix}-wizard`}>
      <PageHeader
        title={title}
        subtitle={
          <>
            {subtitle}
            {lines.length > 0 && <span className="badge badge-draft" style={{ marginLeft: 8 }}>чернетка autosave</span>}
          </>
        }
        breadcrumbs={[{ label: 'Операції', to: '/' }, { label: title }]}
      />
      {error && (
        <div className="error-box" role="alert">
          {error}
        </div>
      )}
      {ok && (
        <div className="card doc-ok" style={{ marginBottom: '1rem' }} data-testid={`${testIdPrefix}-ok`}>
          {ok}
        </div>
      )}

      <form className="card doc-form" onSubmit={submit}>
        <div className="grid-2">
          <label className="field">
            <span className="muted">{showTargetWarehouse ? 'Зі складу' : 'Склад'}</span>
            <Combobox
              options={whOptions}
              value={warehouseId}
              onChange={setWarehouseId}
              placeholder="Склад…"
              allowClear={false}
              testId={`${testIdPrefix}-warehouse`}
            />
          </label>
          {showTargetWarehouse && (
            <label className="field">
              <span className="muted">На склад</span>
              <Combobox
                options={whOptions}
                value={targetWarehouseId}
                onChange={setTargetWarehouseId}
                placeholder="Склад призначення…"
                allowClear={false}
                testId={`${testIdPrefix}-target-warehouse`}
              />
            </label>
          )}
          {showPartner && (
            <label className="field">
              <span className="muted">Партнер</span>
              <Combobox
                options={partnerOptions}
                value={partnerId}
                onChange={setPartnerId}
                placeholder="Пошук партнера…"
                testId={`${testIdPrefix}-partner`}
              />
            </label>
          )}
        </div>

        <div className="doc-scan-row">
          <input
            ref={scanRef}
            className="doc-scan-input"
            value={scan}
            onChange={(e) => setScan(e.target.value)}
            placeholder="Штрихкод / артикул / назва + Enter"
            data-testid={`${testIdPrefix}-scan`}
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault()
                void onScanSubmit(e as unknown as FormEvent)
              }
            }}
          />
          <button className="btn btn-ghost" type="button" onClick={() => void onScanSubmit({ preventDefault() {} } as FormEvent)}>
            Скан
          </button>
        </div>

        <div className="toolbar" style={{ marginTop: '0.75rem' }}>
          <Combobox
            options={productOptions}
            value={productId}
            onChange={(id) => onPickProduct(id)}
            placeholder="Пошук товару…"
            testId={`${testIdPrefix}-product`}
            allowClear={false}
          />
          {documentType !== DocumentType.Revaluation && (
            <input
              type="number"
              min={allowZeroQty ? 0 : 0.001}
              step="any"
              value={qty}
              onChange={(e) => setQty(Number(e.target.value))}
              style={{ width: 90, minWidth: 90, flex: 'none' }}
              title={qtyLabel}
              data-testid={`${testIdPrefix}-qty`}
              className="money"
            />
          )}
          {showPrices !== 'none' && (
            <input
              type="number"
              min={0}
              step="any"
              value={price}
              onChange={(e) => setPrice(Number(e.target.value))}
              style={{ width: 110, minWidth: 110, flex: 'none' }}
              title={priceLabel}
              data-testid={`${testIdPrefix}-price`}
              className="money"
            />
          )}
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => void addLine()}
            data-testid={`${testIdPrefix}-add-line`}
          >
            {isWholesale ? '+ з гуртовою' : 'Додати'}
          </button>
        </div>

        {lines.length > 0 ? (
          <div className="doc-lines-wrap">
            <table className="doc-lines">
              <thead>
                <tr>
                  <th>Товар</th>
                  <th>{qtyLabel}</th>
                  {showPrices !== 'none' && <th>{priceLabel}</th>}
                  {showPrices !== 'none' && <th>Сума</th>}
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {lines.map((l) => (
                  <tr key={l.productId}>
                    <td>
                      <div>{l.name}</div>
                      {l.barcode && <div className="muted" style={{ fontSize: '0.8rem' }}>{l.barcode}</div>}
                    </td>
                    <td>
                      <input
                        type="number"
                        min={allowZeroQty ? 0 : 0.001}
                        step="any"
                        className="money"
                        style={{ width: 90 }}
                        value={l.quantity}
                        disabled={documentType === DocumentType.Revaluation}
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
                    {showPrices !== 'none' && (
                      <td>
                        <input
                          type="number"
                          min={0}
                          step="any"
                          className="money"
                          style={{ width: 100 }}
                          value={l.price}
                          onChange={(e) =>
                            setLines((prev) =>
                              prev.map((x) =>
                                x.productId === l.productId
                                  ? { ...x, price: Number(e.target.value) }
                                  : x,
                              ),
                            )
                          }
                        />
                      </td>
                    )}
                    {showPrices !== 'none' && <td className="money">{money(l.quantity * l.price)}</td>}
                    <td>
                      <button
                        type="button"
                        className="btn btn-ghost"
                        onClick={() =>
                          setLines((prev) => prev.filter((x) => x.productId !== l.productId))
                        }
                        aria-label="Видалити рядок"
                      >
                        ✕
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : (
          <EmptyState
            title="Додайте позиції"
            description="Скануйте штрихкод або оберіть товар combobox · Ctrl+Z — скасувати рядок"
          />
        )}

        <div className="doc-footer" data-testid={`${testIdPrefix}-footer`}>
          <div className="doc-total">
            <span className="muted">Разом</span>
            <strong className="money" data-testid={`${testIdPrefix}-total`}>
              {showPrices === 'none' ? `${lines.length} поз.` : money(total)}
            </strong>
            {showPrices !== 'none' && <span className="muted">· {lines.length} поз.</span>}
          </div>
          <div className="toolbar" style={{ margin: 0 }}>
            <button
              className="btn btn-ghost"
              type="button"
              disabled={lines.length === 0 || busy}
              onClick={async () => {
                const okClear = await confirmDialog({
                  title: 'Очистити документ?',
                  body: `Буде видалено ${lines.length} позицій (чернетку теж).`,
                  confirmLabel: 'Очистити',
                  danger: true,
                })
                if (okClear) {
                  setLines([])
                  localStorage.removeItem(draftKey)
                }
              }}
            >
              Очистити
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              disabled={lines.length === 0 || busy}
              data-testid={`${testIdPrefix}-draft`}
              onClick={() => void saveDocument(false)}
            >
              Чернетка
            </button>
            <button
              className="btn btn-success btn-lg"
              type="submit"
              disabled={lines.length === 0 || busy}
              data-testid={`${testIdPrefix}-submit`}
            >
              {busy ? 'Проведення…' : submitLabel}
            </button>
          </div>
        </div>
      </form>

      <div className="card" style={{ padding: 0 }}>
        <div className="doc-history-title">Останні документи</div>
        <table>
          <thead>
            <tr>
              <th>Номер</th>
              <th>Дата</th>
              {showTargetWarehouse ? (
                <>
                  <th>З</th>
                  <th>На</th>
                </>
              ) : (
                <th>Партнер</th>
              )}
              <th className="money">Сума</th>
              <th>Статус</th>
            </tr>
          </thead>
          <tbody>
            {docs.map((d) => (
              <tr key={d.id}>
                <td>{d.number}</td>
                <td>{formatDateTime(d.documentDate)}</td>
                {showTargetWarehouse ? (
                  <>
                    <td>{d.warehouseName || '—'}</td>
                    <td>{d.targetWarehouseName || '—'}</td>
                  </>
                ) : (
                  <td>{d.partnerName || '—'}</td>
                )}
                <td className="money">{money(d.totalAmount)}</td>
                <td>
                  <span className={d.status === 1 ? 'badge badge-ok' : 'badge badge-draft'}>
                    {d.status === 1 ? 'Проведено' : 'Чернетка'}
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {docs.length === 0 && (
          <EmptyState title="Ще немає документів цього типу" description="Проведіть перший документ вище" />
        )}
      </div>
    </div>
  )
}
