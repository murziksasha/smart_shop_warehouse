import { useEffect, useRef, useState } from 'react'
import {
  api,
  type Product,
  type Warehouse,
  type CashShift,
  type Doc,
  type Partner,
  DocumentType,
  money,
} from '../api/client'
import { useAuth } from '../store/auth'
import './PosPage.css'

type CartLine = {
  productId: string
  name: string
  barcode?: string
  price: number
  quantity: number
  discountPercent: number
}

type HeldCheck = { id: string; lines: CartLine[]; partner?: Partner | null; at: string }

type FiscalChip = {
  mode: 'mock' | 'live' | 'off' | 'unknown'
  shift: string
  lastError?: string
}

function playErrorBeep() {
  try {
    const Ctx = window.AudioContext || (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext
    if (!Ctx) return
    const ctx = new Ctx()
    const o = ctx.createOscillator()
    const g = ctx.createGain()
    o.type = 'square'
    o.frequency.value = 220
    g.gain.value = 0.08
    o.connect(g)
    g.connect(ctx.destination)
    o.start()
    setTimeout(() => {
      o.frequency.value = 140
    }, 90)
    setTimeout(() => {
      o.stop()
      void ctx.close()
    }, 220)
  } catch {
    /* autoplay / unsupported */
  }
}

function humanizePosError(msg: string): string {
  const m = (msg || '').toLowerCase()
  if (!msg) return 'Невідома помилка'
  if (m.includes('товар не знайдено') || m.includes('not found'))
    return 'Товар не знайдено. Перевірте штрихкод або F2 — пошук за назвою.'
  if (
    m.includes('недостатн') ||
    (m.includes('немає') && m.includes('залиш')) ||
    m.includes('немає на складі')
  )
    return `${msg} Зробіть прихід або зменшіть кількість у чеку.`
  if (m.includes('зміну') || m.includes('shift'))
    return msg.includes('відкри') ? msg : 'Спочатку відкрийте касову зміну (кнопка зверху).'
  if (m.includes('checkbox') || m.includes('фіскал') || m.includes('fiscal'))
    return msg
  if (m.includes('network') || m.includes('failed to fetch'))
    return 'Немає зв’язку з сервером. Перевірте мережу або збережіть у офлайн-чергу.'
  return msg
}

export function PosPage() {
  const { user } = useAuth()
  const scanRef = useRef<HTMLInputElement>(null)
  const [scan, setScan] = useState('')
  const [cart, setCart] = useState<CartLine[]>([])
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [centerId, setCenterId] = useState('')
  const [shift, setShift] = useState<CashShift | null>(null)
  const [partner, setPartner] = useState<Partner | null>(null)
  const [partnerQuery, setPartnerQuery] = useState('')
  const [paidCash, setPaidCash] = useState(0)
  const [paidCard, setPaidCard] = useState(0)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [showSearch, setShowSearch] = useState(false)
  const [searchQ, setSearchQ] = useState('')
  const [searchHits, setSearchHits] = useState<Product[]>([])
  const [held, setHeld] = useState<HeldCheck[]>(() => {
    try {
      return JSON.parse(localStorage.getItem('sft_held') || '[]')
    } catch {
      return []
    }
  })
  const [shiftReport, setShiftReport] = useState<Record<string, unknown> | null>(null)
  const [lastSaleId, setLastSaleId] = useState<string | null>(null)
  const [useBonus, setUseBonus] = useState(0)
  const [giftCode, setGiftCode] = useState('')
  const [giftPay, setGiftPay] = useState(0)
  const [weight, setWeight] = useState<number | null>(null)
  const [fiscalInfo, setFiscalInfo] = useState('')
  const [showMorePay, setShowMorePay] = useState(false)
  const [fiscalChip, setFiscalChip] = useState<FiscalChip>({ mode: 'unknown', shift: '—' })

  function reportError(msg: string) {
    const text = humanizePosError(msg)
    setError(text)
    playErrorBeep()
    scanRef.current?.focus()
  }

  useEffect(() => {
    document.body.classList.add('pos-fullscreen')
    return () => document.body.classList.remove('pos-fullscreen')
  }, [])

  // Keep focus on scanner when not typing in another field
  useEffect(() => {
    const keep = () => {
      const el = document.activeElement as HTMLElement | null
      if (!el) {
        scanRef.current?.focus()
        return
      }
      const tag = el.tagName
      if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || el.isContentEditable) return
      if (el.closest('.pos-modal')) return
      scanRef.current?.focus()
    }
    const t = window.setInterval(keep, 2500)
    window.addEventListener('click', keep)
    return () => {
      clearInterval(t)
      window.removeEventListener('click', keep)
    }
  }, [])

  // Fiscal status chip (wave 18)
  useEffect(() => {
    let alive = true
    const load = async () => {
      try {
        const s = await api<{ enabled?: boolean; liveMode?: boolean; provider?: string }>('/api/prro/settings')
        if (!alive) return
        if (!s.enabled) {
          setFiscalChip({ mode: 'off', shift: 'вимкнено' })
          return
        }
        const mode: FiscalChip['mode'] = s.liveMode ? 'live' : 'mock'
        if (!s.liveMode) {
          setFiscalChip({ mode, shift: 'simulate' })
          return
        }
        try {
          const st = await api<{ ok?: boolean; status?: string; error?: string; mode?: string }>(
            '/api/prro/checkbox/shift',
          )
          if (!alive) return
          setFiscalChip({
            mode,
            shift: st.status || '—',
            lastError: st.error || undefined,
          })
        } catch (e) {
          if (!alive) return
          setFiscalChip({
            mode,
            shift: 'помилка',
            lastError: e instanceof Error ? e.message : 'статус недоступний',
          })
        }
      } catch {
        if (alive) setFiscalChip({ mode: 'unknown', shift: '—' })
      }
    }
    void load()
    const t = window.setInterval(load, 60_000)
    return () => {
      alive = false
      clearInterval(t)
    }
  }, [])

  useEffect(() => {
    api<Warehouse[]>('/api/warehouse/warehouses').then((w) => {
      setWarehouses(w)
      if (w[0]) {
        setWarehouseId(w[0].id)
        setCenterId(w[0].accountingCenterId)
      }
    })
    // wave 15: load server held receipts
    api<any[]>('/api/pos/held')
      .then((serverHeld) => {
        if (!serverHeld?.length) return
        const mapped: HeldCheck[] = serverHeld.map((h) => {
          try {
            const p = JSON.parse(h.payloadJson || '{}')
            return {
              id: h.id,
              lines: p.lines || [],
              partner: p.partner || null,
              at: h.createdAt,
            }
          } catch {
            return { id: h.id, lines: [], at: h.createdAt }
          }
        })
        setHeld((local) => {
          const ids = new Set(mapped.map((m) => m.id))
          return [...mapped, ...local.filter((l) => !ids.has(l.id))].slice(0, 15)
        })
      })
      .catch(() => {})
    scanRef.current?.focus()
  }, [])

  useEffect(() => {
    if (!centerId) return
    api<CashShift>(`/api/cash/shift/open?accountingCenterId=${centerId}`)
      .then(setShift)
      .catch(() => setShift(null))
  }, [centerId])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'F2') {
        e.preventDefault()
        setShowSearch(true)
      }
      if (e.key === 'F3') {
        e.preventDefault()
        document.getElementById('pos-partner')?.focus()
      }
      if (e.key === 'F8') {
        e.preventDefault()
        void checkout('cash')
      }
      if (e.key === 'F9') {
        e.preventDefault()
        holdCheck()
      }
      if (e.key === 'Escape') {
        setShowSearch(false)
        if (cart.length) {
          setCart((prev) => prev.slice(0, -1))
        }
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  })

  const baseTotal = cart.reduce((s, l) => s + l.price * l.quantity * (1 - l.discountPercent / 100), 0)
  const partnerDiscount = partner?.discountPercent ?? 0
  const totalBeforePay = Math.round(baseTotal * (1 - partnerDiscount / 100) * 100) / 100
  const total = Math.max(0, Math.round((totalBeforePay - useBonus - giftPay) * 100) / 100)

  function persistHeld(next: HeldCheck[]) {
    setHeld(next)
    localStorage.setItem('sft_held', JSON.stringify(next))
  }

  function addProduct(p: Product, qty = 1) {
    const lineDiscount = 0
    setCart((prev) => {
      const i = prev.findIndex((x) => x.productId === p.id)
      if (i >= 0) {
        const copy = [...prev]
        copy[i] = { ...copy[i], quantity: copy[i].quantity + qty }
        return copy
      }
      return [
        ...prev,
        {
          productId: p.id,
          name: p.name,
          barcode: p.barcode,
          price: p.retailPrice,
          quantity: qty,
          discountPercent: lineDiscount,
        },
      ]
    })
    setMessage(`${p.name} +${qty}`)
  }

  async function onScanSubmit(e: React.FormEvent) {
    e.preventDefault()
    const code = scan.trim()
    if (!code) return
    setError('')
    try {
      let product: Product
      try {
        product = await api<Product>(`/api/products/by-barcode/${encodeURIComponent(code)}`)
      } catch {
        const list = await api<Product[]>(`/api/products?q=${encodeURIComponent(code)}`)
        if (!list[0]) throw new Error('Товар не знайдено')
        product = list[0]
      }
      addProduct(product)
      setScan('')
    } catch (err) {
      reportError(err instanceof Error ? err.message : 'Помилка')
    }
    scanRef.current?.focus()
  }

  async function searchProducts() {
    const list = await api<Product[]>(`/api/products?q=${encodeURIComponent(searchQ)}`)
    setSearchHits(list)
  }

  async function findPartner() {
    setError('')
    try {
      if (!partnerQuery.trim()) {
        setPartner(null)
        return
      }
      try {
        const p = await api<Partner>(`/api/partners/by-card/${encodeURIComponent(partnerQuery.trim())}`)
        setPartner(p)
        setMessage(`Клієнт: ${p.name}, знижка ${p.discountPercent}%`)
      } catch {
        const list = await api<Partner[]>(`/api/partners?kind=1&q=${encodeURIComponent(partnerQuery)}`)
        if (!list[0]) throw new Error('Клієнта не знайдено')
        setPartner(list[0])
        setMessage(`Клієнт: ${list[0].name}`)
      }
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function openShift() {
    setError('')
    try {
      const s = await api<CashShift>('/api/cash/shift/open', {
        method: 'POST',
        body: JSON.stringify({ accountingCenterId: centerId, openingCash: 0 }),
      })
      setShift(s)
      setMessage('Зміну відкрито')
    } catch (err) {
      reportError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  async function closeShift() {
    if (!shift) return
    try {
      const report = await api<Record<string, unknown>>(`/api/cash/shift/${shift.id}/report`)
      setShiftReport(report)
      await api(`/api/cash/shift/${shift.id}/close`, {
        method: 'POST',
        body: JSON.stringify({ closingCash: Number(report.salesCash ?? 0) }),
      })
      setShift(null)
      setMessage('Зміну закрито (Z-звіт нижче)')
    } catch (err) {
      reportError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  async function showXReport() {
    if (!shift) return
    try {
      setShiftReport(await api(`/api/cash/shift/${shift.id}/report`))
    } catch (err) {
      reportError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  async function holdCheck() {
    if (cart.length === 0) return
    const item: HeldCheck = {
      id: crypto.randomUUID(),
      lines: cart,
      partner,
      at: new Date().toISOString(),
    }
    persistHeld([item, ...held].slice(0, 10))
    try {
      const res = await api<{ id: string }>('/api/pos/held', {
        method: 'POST',
        body: JSON.stringify({
          clientKey: item.id,
          warehouseId,
          partnerId: partner?.id ?? null,
          label: `POS ${new Date().toLocaleTimeString('uk-UA')}`,
          payloadJson: JSON.stringify({ lines: cart, partner }),
        }),
      })
      item.id = res.id
      persistHeld([item, ...held.filter((h) => h.id !== item.id)].slice(0, 10))
      setMessage('Чек відкладено на сервер (F9)')
    } catch {
      setMessage('Чек відкладено локально (F9) — сервер недоступний')
    }
    setCart([])
    setPartner(null)
  }

  async function restoreHeld(id: string) {
    const item = held.find((h) => h.id === id)
    if (!item) return
    setCart(item.lines)
    setPartner(item.partner ?? null)
    persistHeld(held.filter((h) => h.id !== id))
    try {
      await api(`/api/pos/held/${id}`, { method: 'DELETE' })
    } catch {
      /* local only */
    }
    setMessage('Відкладений чек відновлено')
  }

  async function printReceipt(docId: string) {
    try {
      const res = await api<{
        sentToAgent: boolean
        agentStatus?: string
        message?: string
      }>(`/api/print/receipt/${docId}`, {
        method: 'POST',
      })
      if (res.sentToAgent) {
        setMessage(res.message || 'Чек відправлено на друк')
      } else {
        reportError(res.message || `Чек не надруковано (agent: ${res.agentStatus || 'offline'}). Повторіть друк.`)
      }
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Друк не вдався')
    }
  }

  async function readWeight() {
    try {
      const w = await fetch('http://127.0.0.1:5088/scales/weight').then((r) => r.json())
      setWeight(w.kg)
      setMessage(`Вага: ${w.kg} кг`)
    } catch {
      reportError('Ваги недоступні (запустіть agent на 5088)')
    }
  }

  async function payTerminal() {
    try {
      const res = await fetch('http://127.0.0.1:5088/terminal/pay', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ amount: total }),
      }).then((r) => r.json())
      if (res.status === 'approved') {
        setPaidCard(total)
        setMessage(`Термінал OK RRN ${res.rrn}`)
        await checkout('card')
      }
    } catch {
      reportError('Банк. термінал недоступний (agent)')
    }
  }

  async function enqueueOffline() {
    if (cart.length === 0 || !shift) return
    const clientKey = `off-${crypto.randomUUID()}`
    const payload = {
      clientKey,
      document: {
        type: DocumentType.Sale,
        warehouseId,
        partnerId: partner?.id ?? null,
        cashShiftId: shift.id,
        postImmediately: true,
        paidCash: total,
        paymentMethod: 1,
        lines: cart.map((l) => ({
          productId: l.productId,
          quantity: l.quantity,
          price: l.price,
          discountPercent: l.discountPercent + partnerDiscount,
        })),
      },
    }
    try {
      if (!navigator.onLine) throw new Error('offline')
      await api('/api/offline/enqueue', {
        method: 'POST',
        body: JSON.stringify(payload),
      })
      setMessage(`Офлайн-черга: ${clientKey.slice(0, 12)}…`)
      setCart([])
    } catch {
      // hybrid: local queue until online
      const q = JSON.parse(localStorage.getItem('sft_pos_offline_queue') || '[]')
      q.push(payload)
      localStorage.setItem('sft_pos_offline_queue', JSON.stringify(q))
      setMessage(`Збережено локально (hybrid). У черзі: ${q.length}`)
      setCart([])
    }
  }

  async function checkout(method: 'cash' | 'card' | 'mixed') {
    if (cart.length === 0) return
    if (!shift) {
      reportError('Спочатку відкрийте касову зміну')
      return
    }
    setBusy(true)
    setError('')
    try {
      let cash = paidCash
      let card = paidCard
      if (method === 'cash') {
        cash = total
        card = 0
      } else if (method === 'card') {
        card = total
        cash = 0
      }

      const lineDiscountExtra = partnerDiscount
      const doc = await api<Doc>('/api/documents', {
        method: 'POST',
        body: JSON.stringify({
          type: DocumentType.Sale,
          warehouseId,
          partnerId: partner?.id ?? null,
          cashShiftId: shift.id,
          relatedDocumentId: null,
          postImmediately: true,
          paidCash: cash,
          paidCard: card,
          paidBonus: useBonus,
          paidGiftCert: giftPay,
          giftCertCode: giftCode || null,
          paymentMethod: method === 'cash' ? 1 : method === 'card' ? 2 : 3,
          lines: cart.map((l) => ({
            productId: l.productId,
            quantity: l.quantity,
            price: l.price,
            discountPercent: Math.min(100, l.discountPercent + lineDiscountExtra),
          })),
        }),
      })
      setMessage(`Продаж ${doc.number}: ${money(doc.totalAmount)}`)
      const fs = doc.fiscalStatus ?? 0
      // FiscalStatus: None=0 Pending=1 Fiscalized=2 Failed=3
      if (fs === 3) {
        reportError('Фіскалізація Failed — перевірте пРРО. Якщо Live+блок увімкнено, продаж не мав пройти.')
      } else if (fs === 2 || doc.fiscalFiscalNumber) {
        setFiscalInfo(
          doc.fiscalFiscalNumber
            ? `Фіскал № ${doc.fiscalFiscalNumber} ✓`
            : 'Фіскал: OK',
        )
      } else {
        setFiscalInfo(fs === 0 ? 'Фіскал: вимкнено / не застосовано' : `Фіскал: статус ${fs}`)
      }
      setLastSaleId(doc.id)
      setCart([])
      setPaidCash(0)
      setPaidCard(0)
      setUseBonus(0)
      setGiftPay(0)
      setGiftCode('')
      setPartner(null)
      setPartnerQuery('')
      // customer display
      fetch('http://127.0.0.1:5088/display', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ total: doc.totalAmount, thankYou: true }),
      }).catch(() => {})
      await printReceipt(doc.id)
    } catch (err) {
      reportError(err instanceof Error ? err.message : 'Помилка оплати')
    } finally {
      setBusy(false)
      scanRef.current?.focus()
    }
  }

  async function returnLast() {
    if (!lastSaleId) {
      reportError('Немає останнього чека')
      return
    }
    try {
      const doc = await api<Doc>(`/api/documents/sales/${lastSaleId}/return`, {
        method: 'POST',
        body: JSON.stringify({ cashShiftId: shift?.id ?? null }),
      })
      setMessage(`Повернення ${doc.number}`)
      setLastSaleId(null)
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Помилка')
    }
  }

  const fiscalLabel =
    fiscalChip.mode === 'off'
      ? 'пРРО вимк.'
      : fiscalChip.mode === 'mock'
        ? `пРРО Mock · ${fiscalChip.shift}`
        : fiscalChip.mode === 'live'
          ? `пРРО Live · ${fiscalChip.shift}`
          : 'пРРО …'

  return (
    <div className="pos">
      <div className="pos-main">
        <div className="pos-top">
          <div>
            <h1 className="page-title" style={{ marginBottom: 0 }}>
              Каса
            </h1>
            <p className="muted" style={{ margin: '0.2rem 0 0' }}>
              {user?.displayName}
              {shift ? ` · зміна з ${new Date(shift.openedAt).toLocaleTimeString('uk-UA')}` : ' · зміна закрита'}
              {' · '}
              <span className="muted">F2 товар · F3 клієнт · F8 готівка · F9 відкласти · Esc</span>
            </p>
            <div
              className={`pos-fiscal-chip pos-fiscal-${fiscalChip.mode}${fiscalChip.lastError ? ' pos-fiscal-err' : ''}`}
              title={fiscalChip.lastError || fiscalLabel}
            >
              {fiscalLabel}
              {fiscalChip.lastError ? ` · ${fiscalChip.lastError.slice(0, 80)}` : ''}
            </div>
          </div>
          <div className="pos-shift-actions">
            <button
              className="btn btn-ghost"
              type="button"
              onClick={() => (window.location.href = '/')}
              title="Вийти з full-screen POS"
            >
              Офіс
            </button>
            {!shift ? (
              <button className="btn btn-primary" type="button" onClick={openShift}>
                Відкрити зміну
              </button>
            ) : (
              <>
                <button className="btn btn-ghost" type="button" onClick={showXReport}>
                  X-звіт
                </button>
                <button className="btn btn-ghost" type="button" onClick={closeShift}>
                  Z / Закрити
                </button>
              </>
            )}
            <select
              value={warehouseId}
              onChange={(e) => {
                setWarehouseId(e.target.value)
                const w = warehouses.find((x) => x.id === e.target.value)
                if (w) setCenterId(w.accountingCenterId)
              }}
            >
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name}
                </option>
              ))}
            </select>
          </div>
        </div>

        {error && <div className="error-box">{error}</div>}
        {message && <div className="pos-msg">{message}</div>}

        <div className="toolbar">
          <input
            id="pos-partner"
            placeholder="Клієнт / дисконт-картка (F3)"
            value={partnerQuery}
            onChange={(e) => setPartnerQuery(e.target.value)}
            onKeyDown={(e) => e.key === 'Enter' && (e.preventDefault(), findPartner())}
          />
          <button className="btn btn-ghost" type="button" onClick={findPartner}>
            Знайти
          </button>
          {partner && (
            <span className="badge badge-ok">
              {partner.name} · −{partner.discountPercent}%
            </span>
          )}
          <button className="btn btn-ghost" type="button" onClick={() => setShowSearch(true)}>
            F2 Пошук
          </button>
          {lastSaleId && (
            <>
              <button className="btn btn-ghost" type="button" onClick={() => printReceipt(lastSaleId)}>
                Повторити друк
              </button>
              <button className="btn btn-danger" type="button" onClick={returnLast}>
                Повернення останнього
              </button>
            </>
          )}
        </div>

        <form className="pos-scan" onSubmit={onScanSubmit}>
          <input
            ref={scanRef}
            value={scan}
            onChange={(e) => setScan(e.target.value)}
            placeholder="Скануйте штрихкод або введіть назву / артикул (Enter)"
            autoFocus
          />
          <button className="btn btn-primary" type="submit">
            Додати
          </button>
        </form>

        <div className="pos-cart card" style={{ padding: 0 }}>
          <table>
            <thead>
              <tr>
                <th>Товар</th>
                <th>Ціна</th>
                <th>К-сть</th>
                <th>% зниж.</th>
                <th>Сума</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {cart.map((l) => (
                <tr key={l.productId}>
                  <td>
                    <div>{l.name}</div>
                    <div className="muted" style={{ fontSize: '0.8rem' }}>
                      {l.barcode}
                    </div>
                  </td>
                  <td>{l.price.toFixed(2)}</td>
                  <td>
                    <input
                      type="number"
                      min={0.001}
                      step={1}
                      value={l.quantity}
                      style={{ width: 70 }}
                      onChange={(e) =>
                        setCart((prev) =>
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
                      min={0}
                      max={100}
                      value={l.discountPercent}
                      style={{ width: 60 }}
                      onChange={(e) =>
                        setCart((prev) =>
                          prev.map((x) =>
                            x.productId === l.productId
                              ? { ...x, discountPercent: Number(e.target.value) }
                              : x
                          )
                        )
                      }
                    />
                  </td>
                  <td>
                    <strong>
                      {(l.price * l.quantity * (1 - l.discountPercent / 100)).toFixed(2)}
                    </strong>
                  </td>
                  <td>
                    <button
                      className="btn btn-ghost"
                      type="button"
                      onClick={() => setCart((prev) => prev.filter((x) => x.productId !== l.productId))}
                    >
                      ✕
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {cart.length === 0 && <div className="empty">Відскануйте товар для початку</div>}
        </div>

        {held.length > 0 && (
          <div className="card" style={{ marginTop: '0.75rem' }}>
            <strong>Відкладені чеки</strong>
            <div className="toolbar" style={{ marginTop: '0.5rem' }}>
              {held.map((h) => (
                <button key={h.id} className="btn btn-ghost" type="button" onClick={() => restoreHeld(h.id)}>
                  {new Date(h.at).toLocaleTimeString('uk-UA')} · {h.lines.length} поз.
                </button>
              ))}
            </div>
          </div>
        )}

        {shiftReport && (
          <div className="card" style={{ marginTop: '0.75rem' }}>
            <strong>Звіт зміни</strong>
            <pre style={{ margin: '0.5rem 0 0', fontSize: '0.85rem', color: 'var(--text-muted)' }}>
              {JSON.stringify(shiftReport, null, 2)}
            </pre>
          </div>
        )}
      </div>

      <aside className="pos-side card">
        <div className="pos-total-label">До сплати</div>
        <div className="pos-total">{total.toFixed(2)} ₴</div>
        {partnerDiscount > 0 && (
          <div className="muted" style={{ fontSize: '0.85rem' }}>
            Знижка клієнта {partnerDiscount}%
          </div>
        )}

        {weight != null && <div className="muted">Вага: {weight} кг</div>}
        {fiscalInfo && <div className="pos-msg">{fiscalInfo}</div>}

        <button
          className="btn btn-success btn-lg"
          type="button"
          disabled={busy || cart.length === 0}
          onClick={() => checkout('cash')}
        >
          Готівка (F8)
        </button>
        <button
          className="btn btn-primary btn-lg"
          type="button"
          disabled={busy || cart.length === 0}
          onClick={() => payTerminal()}
        >
          Термінал
        </button>
        <button
          className="btn btn-ghost btn-lg"
          type="button"
          disabled={busy || cart.length === 0}
          onClick={() => checkout('mixed')}
        >
          Змішана
        </button>
        <button className="btn btn-ghost" type="button" onClick={holdCheck} disabled={cart.length === 0}>
          Відкласти (F9)
        </button>
        <button className="btn btn-danger" type="button" onClick={() => setCart([])}>
          Очистити чек
        </button>

        <button className="btn btn-ghost" type="button" onClick={() => setShowMorePay((v) => !v)}>
          {showMorePay ? 'Сховати додатково' : 'Ще… (бонуси, ваги, офлайн)'}
        </button>
        {showMorePay && (
          <>
            <label className="field">
              <span className="muted">Готівка (змішана)</span>
              <input type="number" value={paidCash} onChange={(e) => setPaidCash(Number(e.target.value))} />
            </label>
            <label className="field">
              <span className="muted">Картка (змішана)</span>
              <input type="number" value={paidCard} onChange={(e) => setPaidCard(Number(e.target.value))} />
            </label>
            <label className="field">
              <span className="muted">Бонуси (списати)</span>
              <input type="number" value={useBonus} onChange={(e) => setUseBonus(Number(e.target.value))} />
            </label>
            <label className="field">
              <span className="muted">Сертифікат код</span>
              <input value={giftCode} onChange={(e) => setGiftCode(e.target.value)} placeholder="GC-DEMO-1000" />
            </label>
            <label className="field">
              <span className="muted">Сертифікат ₴</span>
              <input type="number" value={giftPay} onChange={(e) => setGiftPay(Number(e.target.value))} />
            </label>
            <button className="btn btn-ghost" type="button" onClick={readWeight}>
              Ваги
            </button>
            <button className="btn btn-ghost" type="button" onClick={enqueueOffline} disabled={cart.length === 0}>
              Офлайн-черга
            </button>
          </>
        )}
      </aside>

      {showSearch && (
        <div className="pos-modal" onClick={() => setShowSearch(false)}>
          <div className="pos-modal-card" onClick={(e) => e.stopPropagation()}>
            <h3 style={{ marginTop: 0 }}>Пошук товару (F2)</h3>
            <div className="toolbar">
              <input
                autoFocus
                value={searchQ}
                onChange={(e) => setSearchQ(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && (e.preventDefault(), searchProducts())}
                placeholder="Назва / артикул / штрихкод"
              />
              <button className="btn btn-primary" type="button" onClick={searchProducts}>
                Знайти
              </button>
            </div>
            <div style={{ maxHeight: 320, overflow: 'auto' }}>
              {searchHits.map((p) => (
                <button
                  key={p.id}
                  type="button"
                  className="btn btn-ghost"
                  style={{ display: 'flex', width: '100%', justifyContent: 'space-between', marginBottom: 4 }}
                  onClick={() => {
                    addProduct(p)
                    setShowSearch(false)
                    scanRef.current?.focus()
                  }}
                >
                  <span>{p.name}</span>
                  <span>{p.retailPrice.toFixed(2)}</span>
                </button>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
