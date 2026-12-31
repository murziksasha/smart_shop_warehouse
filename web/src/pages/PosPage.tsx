import { useEffect, useRef, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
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
import { EmptyState } from '../components/EmptyState'
import { IconCash, IconMinus, IconPlus, IconPrinter, IconX } from '../components/Icons'
import { PrintPreviewModal } from '../components/PrintPreviewModal'
import { confirmDialog } from '../components/ConfirmDialog'
import { trapFocus } from '../lib/focusTrap'
import { useBrand } from '../store/brand'
import { track } from '../lib/telemetry'
import { getStationPinSet, requestSoftLock } from '../components/SoftLock'
import './PosPage.css'

type CartLine = {
  productId: string
  name: string
  barcode?: string
  price: number
  quantity: number
  discountPercent: number
  purchasePrice?: number
}

type HeldCheck = { id: string; lines: CartLine[]; partner?: Partner | null; at: string; label?: string }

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
  const [lastSaleId, setLastSaleId] = useState<string | null>(() => {
    try {
      return sessionStorage.getItem('sft_last_sale_id')
    } catch {
      return null
    }
  })
  const [lastSaleNumber, setLastSaleNumber] = useState<string | null>(() => {
    try {
      return sessionStorage.getItem('sft_last_sale_no')
    } catch {
      return null
    }
  })
  const [saleComment, setSaleComment] = useState('')
  const [liveSummary, setLiveSummary] = useState<{
    salesCount: number
    salesCash: number
    salesCard: number
    netSales: number
    avgCheck: number
    expectedCash: number
    topProducts?: { name: string; qty: number; revenue: number }[]
  } | null>(null)
  const [cashMoveKind, setCashMoveKind] = useState<'out' | 'collection' | 'in'>('out')
  const [cashMoveAmount, setCashMoveAmount] = useState(0)
  const [cashMoveNote, setCashMoveNote] = useState('')
  const [giftInfo, setGiftInfo] = useState<{
    usable: boolean
    balance: number
    message: string
  } | null>(null)
  const [shiftNote, setShiftNote] = useState('')
  const [promos, setPromos] = useState<{ id: string; name: string; value: number; kind: number }[]>([])
  const [offlineServer, setOfflineServer] = useState<{ pending: number; failed: number } | null>(null)
  const [favorites, setFavorites] = useState<Product[]>([])
  const [returnReasons, setReturnReasons] = useState<string[]>([])
  const [returnReason, setReturnReason] = useState('')
  const [periodStatus, setPeriodStatus] = useState<{
    lockedToday: boolean
    message: string
    lastClosedTo?: string
  } | null>(null)
  const [lastReceipt, setLastReceipt] = useState<{
    lines: { name: string; qty: number; sum: number }[]
    total: number
  } | null>(null)
  const [useBonus, setUseBonus] = useState(0)
  const [giftCode, setGiftCode] = useState('')
  const [giftPay, setGiftPay] = useState(0)
  const [weight, setWeight] = useState<number | null>(null)
  const [fiscalInfo, setFiscalInfo] = useState('')
  const [showMorePay, setShowMorePay] = useState(false)
  const [payDrawer, setPayDrawer] = useState<'cash' | 'card' | 'mixed' | null>(null)
  const [payCashInput, setPayCashInput] = useState(0)
  const [showPrintPreview, setShowPrintPreview] = useState(false)
  const [showNumpad, setShowNumpad] = useState(() => localStorage.getItem('sft_pos_numpad') === '1')
  const [soundsOn, setSoundsOn] = useState(() => localStorage.getItem('sft_pos_sounds') !== '0')
  const [searchParams] = useSearchParams()
  const [posMode, setPosMode] = useState<'sale' | 'return'>(() =>
    searchParams.get('mode') === 'return' ? 'return' : 'sale',
  )
  const [returnNumber, setReturnNumber] = useState('')
  const [returnSaleId, setReturnSaleId] = useState<string | null>(null)
  const [returnHits, setReturnHits] = useState<
    { id: string; number: string; totalAmount: number; lines: { productId: string; productName?: string; quantity: number; price: number; discountPercent: number; purchasePrice?: number; barcode?: string }[] }[]
  >([])
  const [recentSales, setRecentSales] = useState<
    { id: string; number: string; totalAmount: number; partnerName?: string }[]
  >([])
  const [quickIds, setQuickIds] = useState<string[]>(() => {
    try {
      return JSON.parse(localStorage.getItem('sft_pos_quick') || '[]') as string[]
    } catch {
      return []
    }
  })
  const [quickProducts, setQuickProducts] = useState<Product[]>([])
  const [cameraOn, setCameraOn] = useState(false)
  const [customerDisplayOn, setCustomerDisplayOn] = useState(
    () => localStorage.getItem('sft_customer_display') !== '0',
  )
  const [stockByProduct, setStockByProduct] = useState<Record<string, number>>({})
  const [stationCode, setStationCode] = useState(
    () => localStorage.getItem('sft_station_code') || 'default',
  )
  const [partnerBalance, setPartnerBalance] = useState<{
    receivable: number
    payable: number
    bonusBalance: number
    balance: number
  } | null>(null)
  const [fiscalChip, setFiscalChip] = useState<FiscalChip>({ mode: 'unknown', shift: '—' })
  const brandName = useBrand((s) => s.name)
  const [online, setOnline] = useState(() => (typeof navigator !== 'undefined' ? navigator.onLine : true))
  const [offlineQueueLen, setOfflineQueueLen] = useState(() => {
    try {
      return (JSON.parse(localStorage.getItem('sft_pos_offline_queue') || '[]') as unknown[]).length
    } catch {
      return 0
    }
  })

  function reportError(msg: string) {
    const text = humanizePosError(msg)
    setError(text)
    if (soundsOn) playErrorBeep()
    scanRef.current?.focus()
  }

  function persistQuick(ids: string[]) {
    setQuickIds(ids)
    localStorage.setItem('sft_pos_quick', JSON.stringify(ids))
  }

  function addQuick(p: Product) {
    const next = [p.id, ...quickIds.filter((id) => id !== p.id)].slice(0, 12)
    persistQuick(next)
    setQuickProducts((prev) => {
      const map = new Map(prev.map((x) => [x.id, x]))
      map.set(p.id, p)
      return next.map((id) => map.get(id)).filter((x): x is Product => !!x)
    })
  }

  useEffect(() => {
    document.body.classList.add('pos-fullscreen')
    return () => document.body.classList.remove('pos-fullscreen')
  }, [])

  useEffect(() => {
    const on = () => setOnline(true)
    const off = () => setOnline(false)
    window.addEventListener('online', on)
    window.addEventListener('offline', off)
    const tick = () => {
      try {
        setOfflineQueueLen((JSON.parse(localStorage.getItem('sft_pos_offline_queue') || '[]') as unknown[]).length)
      } catch {
        /* ignore */
      }
    }
    const t = window.setInterval(tick, 5000)
    return () => {
      window.removeEventListener('online', on)
      window.removeEventListener('offline', off)
      clearInterval(t)
    }
  }, [])

  // Focus scanner once on mount (do not steal keyboard focus from POS buttons)
  useEffect(() => {
    scanRef.current?.focus()
  }, [])

  const payModalRef = useRef<HTMLDivElement>(null)
  const searchModalRef = useRef<HTMLDivElement>(null)
  const navigate = useNavigate()

  useEffect(() => {
    if (!payDrawer || !payModalRef.current) return
    return trapFocus(payModalRef.current)
  }, [payDrawer])

  useEffect(() => {
    if (!showSearch || !searchModalRef.current) return
    return trapFocus(searchModalRef.current)
  }, [showSearch])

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

  // Wave 46: restore last sale after refresh (for reprint)
  useEffect(() => {
    const qs = shift?.id ? `?cashShiftId=${shift.id}` : ''
    void api<{
      found: boolean
      id?: string
      number?: string
    }>(`/api/pos/last-sale${qs}`)
      .then((r) => {
        if (!r.found || !r.id) return
        setLastSaleId(r.id)
        setLastSaleNumber(r.number || null)
        try {
          sessionStorage.setItem('sft_last_sale_id', r.id)
          if (r.number) sessionStorage.setItem('sft_last_sale_no', r.number)
        } catch {
          /* */
        }
      })
      .catch(() => {})
  }, [shift?.id])

  // Wave 47: poll live shift summary
  useEffect(() => {
    if (!shift?.id) {
      setLiveSummary(null)
      return
    }
    void refreshLiveSummary()
    const t = window.setInterval(() => void refreshLiveSummary(), 45_000)
    return () => clearInterval(t)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [shift?.id])

  // Wave 49: load shift handover note
  useEffect(() => {
    if (!shift?.id) {
      setShiftNote('')
      return
    }
    void api<{ note?: string }>(`/api/cash/shift/${shift.id}/note`)
      .then((r) => setShiftNote(r.note || ''))
      .catch(() => setShiftNote(''))
  }, [shift?.id])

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
              label: h.label || undefined,
            }
          } catch {
            return { id: h.id, lines: [], at: h.createdAt, label: h.label || undefined }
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

  // Wave 39: recent sales for quick return
  useEffect(() => {
    void api<typeof recentSales>('/api/pos/recent-sales?take=8')
      .then(setRecentSales)
      .catch(() => setRecentSales([]))
  }, [])

  // Wave 51–52: promos, offline stats, user favorites
  useEffect(() => {
    void api<{ items: { id: string; name: string; value: number; kind: number }[] }>('/api/pos/promos')
      .then((r) => setPromos(r.items || []))
      .catch(() => setPromos([]))
    void api<{ pending: number; failed: number }>('/api/offline/stats')
      .then((r) => setOfflineServer({ pending: r.pending, failed: r.failed }))
      .catch(() => setOfflineServer(null))
    void api<{ products: Product[] }>('/api/pos/favorites')
      .then((r) =>
        setFavorites(
          (r.products || []).map((p) => ({
            ...p,
            id: (p as { id?: string }).id || (p as { Id?: string }).Id || '',
            isService: false,
            isActive: true,
          })) as Product[],
        ),
      )
      .catch(() => setFavorites([]))
    // Wave 53
    void api<{ items: string[] }>('/api/pos/return-reasons')
      .then((r) => setReturnReasons(r.items || []))
      .catch(() => setReturnReasons([]))
    void api<{ lockedToday: boolean; message: string; lastClosedTo?: string }>('/api/periods/status')
      .then(setPeriodStatus)
      .catch(() => setPeriodStatus(null))
  }, [])

  // Wave 23 + 35 + 44: load quick items for station (reload when station chip changes)
  useEffect(() => {
    const station = stationCode || localStorage.getItem('sft_station_code') || 'default'
    let cancelled = false
    void api<{ productIds: string[]; products: Product[] }>(
      `/api/pos/quick-items?stationCode=${encodeURIComponent(station)}`,
    )
      .then((res) => {
        if (cancelled) return
        if (res.productIds?.length) {
          setQuickIds(res.productIds)
          localStorage.setItem('sft_pos_quick', JSON.stringify(res.productIds))
          if (res.products?.length) {
            setQuickProducts(
              res.products.map((p) => ({
                ...p,
                id: (p as { id?: string }).id || (p as { Id?: string }).Id || '',
              })) as Product[],
            )
            return
          }
        }
      })
      .catch(() => {})
    return () => {
      cancelled = true
    }
  }, [stationCode])

  useEffect(() => {
    if (!quickIds.length) {
      setQuickProducts([])
      return
    }
    let cancelled = false
    Promise.all(
      quickIds.map((id) =>
        api<Product>(`/api/products/${id}`).catch(() => null),
      ),
    ).then((list) => {
      if (!cancelled) setQuickProducts(list.filter((p): p is Product => !!p))
    })
    return () => {
      cancelled = true
    }
  }, [quickIds])

  useEffect(() => {
    if (!centerId) return
    api<CashShift>(`/api/cash/shift/open?accountingCenterId=${centerId}`)
      .then(setShift)
      .catch(() => setShift(null))
  }, [centerId])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      // Don't steal keys while typing in modal inputs except F-keys
      if (e.key === 'F2') {
        e.preventDefault()
        setShowSearch(true)
      }
      if (e.key === 'F3') {
        e.preventDefault()
        document.getElementById('pos-partner')?.focus()
      }
      if (e.key === 'F4') {
        e.preventDefault()
        scanRef.current?.focus()
        scanRef.current?.select()
      }
      if (e.key === 'F6') {
        e.preventDefault()
        void readWeight()
      }
      if (e.key === 'F7') {
        e.preventDefault()
        void payTerminal()
      }
      if (e.key === 'F8') {
        e.preventDefault()
        openPayDrawer('cash')
      }
      if (e.key === 'F9') {
        e.preventDefault()
        holdCheck()
      }
      if (e.key === 'F10') {
        e.preventDefault()
        openPayDrawer('card')
      }
      if (e.key === 'F12') {
        e.preventDefault()
        void enqueueOffline()
      }
      // Wave 46: Ctrl+Shift+P — reprint last sale
      if (e.key === 'P' && e.ctrlKey && e.shiftKey) {
        e.preventDefault()
        void reprintLast()
      }
      if (e.key === 'Escape') {
        if (payDrawer) {
          setPayDrawer(null)
          return
        }
        if (showSearch) {
          setShowSearch(false)
          return
        }
        setScan('')
        setError('')
      }
      if (e.key === '+' || e.key === '=') {
        if ((document.activeElement as HTMLElement)?.tagName === 'INPUT') return
        e.preventDefault()
        setCart((prev) => {
          if (!prev.length) return prev
          const copy = [...prev]
          const last = copy[copy.length - 1]
          copy[copy.length - 1] = { ...last, quantity: last.quantity + 1 }
          return copy
        })
      }
      if (e.key === '-' || e.key === '_') {
        if ((document.activeElement as HTMLElement)?.tagName === 'INPUT') return
        e.preventDefault()
        setCart((prev) => {
          if (!prev.length) return prev
          const copy = [...prev]
          const last = copy[copy.length - 1]
          if (last.quantity <= 1) return copy.slice(0, -1)
          copy[copy.length - 1] = { ...last, quantity: last.quantity - 1 }
          return copy
        })
      }
      // Wave 48: type digits then * → set qty on last cart line (e.g. 5*)
      if (e.key === '*' && (document.activeElement as HTMLElement)?.tagName !== 'INPUT') {
        e.preventDefault()
        const raw = (window as unknown as { __sftQtyBuf?: string }).__sftQtyBuf || ''
        const n = parseFloat(raw.replace(',', '.'))
        ;(window as unknown as { __sftQtyBuf?: string }).__sftQtyBuf = ''
        if (!n || n <= 0) return
        setCart((prev) => {
          if (!prev.length) return prev
          const copy = [...prev]
          const last = copy[copy.length - 1]
          copy[copy.length - 1] = { ...last, quantity: n }
          return copy
        })
        setMessage(`К-сть останнього: ${n}`)
      } else if (
        e.key.length === 1 &&
        /[0-9.,]/.test(e.key) &&
        (document.activeElement as HTMLElement)?.tagName !== 'INPUT' &&
        !(document.activeElement as HTMLElement)?.closest?.('.pos-modal')
      ) {
        const w = window as unknown as { __sftQtyBuf?: string; __sftQtyTimer?: number }
        w.__sftQtyBuf = (w.__sftQtyBuf || '') + e.key
        if (w.__sftQtyTimer) window.clearTimeout(w.__sftQtyTimer)
        w.__sftQtyTimer = window.setTimeout(() => {
          w.__sftQtyBuf = ''
        }, 1500)
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  })

  const baseTotal = cart.reduce((s, l) => s + l.price * l.quantity * (1 - l.discountPercent / 100), 0)
  const partnerDiscount = partner?.discountPercent ?? 0
  const totalBeforePay = Math.round(baseTotal * (1 - partnerDiscount / 100) * 100) / 100
  const total = Math.max(0, Math.round((totalBeforePay - useBonus - giftPay) * 100) / 100)

  // Wave 35: live customer display (after total)
  useEffect(() => {
    if (!customerDisplayOn) return
    const t = window.setTimeout(() => {
      const lines = cart.slice(0, 6).map((l) => ({
        name: l.name,
        qty: l.quantity,
        sum: Math.round(l.price * l.quantity * (1 - l.discountPercent / 100) * 100) / 100,
      }))
      fetch('http://127.0.0.1:5088/display', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          text: lines.map((l) => `${l.name} x${l.qty}`).join('\n') + `\n= ${total.toFixed(2)}`,
          lines,
          total,
          mode: posMode,
        }),
      }).catch(() => {})
    }, 200)
    return () => window.clearTimeout(t)
  }, [cart, total, customerDisplayOn, posMode])

  // Wave 43 + 48: stock for cart (batch API — no N+1)
  useEffect(() => {
    if (!warehouseId || cart.length === 0) {
      setStockByProduct({})
      return
    }
    let cancelled = false
    const ids = [...new Set(cart.map((l) => l.productId))]
    void api<{ items: { productId: string; available: number }[] }>('/api/warehouse/stock/batch', {
      method: 'POST',
      body: JSON.stringify({ productIds: ids, warehouseId }),
    })
      .then((res) => {
        if (cancelled) return
        const map: Record<string, number> = {}
        for (const it of res.items || []) map[it.productId] = it.available
        setStockByProduct(map)
      })
      .catch(() => {
        // fallback per-product
        if (cancelled) return
        void Promise.all(
          ids.map(async (id) => {
            try {
              const s = await api<{
                warehouses: { warehouseId: string; available: number }[]
              }>(`/api/warehouse/stock/by-product/${id}`)
              const wh = s.warehouses?.find((w) => w.warehouseId === warehouseId)
              return [id, wh?.available ?? 0] as const
            } catch {
              return [id, 0] as const
            }
          }),
        ).then((pairs) => {
          if (cancelled) return
          const map: Record<string, number> = {}
          for (const [id, qty] of pairs) map[id] = qty
          setStockByProduct(map)
        })
      })
    return () => {
      cancelled = true
    }
  }, [cart, warehouseId])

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
          purchasePrice: p.purchasePrice ?? 0,
          quantity: qty,
          discountPercent: lineDiscount,
        },
      ]
    })
    setMessage(`${p.name} +${qty}`)
  }

  /** Wave 50: cart margin estimate (client-side from purchase prices). */
  const cartMargin = (() => {
    let rev = 0
    let cost = 0
    for (const l of cart) {
      const lineRev = l.price * l.quantity * (1 - l.discountPercent / 100)
      const lineCost = (l.purchasePrice ?? 0) * l.quantity
      rev += lineRev
      cost += lineCost
    }
    rev = Math.round(rev * 100) / 100
    cost = Math.round(cost * 100) / 100
    const profit = Math.round((rev - cost) * 100) / 100
    const marginPercent = rev > 0 ? Math.round((profit / rev) * 1000) / 10 : 0
    return { revenue: rev, cost, profit, marginPercent }
  })()

  async function onScanSubmit(e: React.FormEvent) {
    e.preventDefault()
    const code = scan.trim()
    if (!code) return
    setError('')
    try {
      // Wave 45: resolve-scan (exact + scale weight EAN + search)
      try {
        const resolved = await api<{
          source: string
          quantity: number
          weightKg?: number
          product: Product
        }>(`/api/products/resolve-scan/${encodeURIComponent(code)}`)
        const qty = resolved.quantity > 0 ? resolved.quantity : 1
        addProduct(resolved.product, qty)
        if (resolved.source === 'scale' && resolved.weightKg != null) {
          setMessage(`${resolved.product.name} · ${resolved.weightKg} кг (ваги)`)
        }
        setScan('')
        scanRef.current?.focus()
        return
      } catch {
        /* fallback legacy */
      }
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

  async function loadPartnerBalance(id: string) {
    try {
      const b = await api<{
        receivable: number
        payable: number
        bonusBalance: number
        balance: number
      }>(`/api/partners/${id}/balance`)
      setPartnerBalance(b)
    } catch {
      setPartnerBalance(null)
    }
  }

  async function findPartner() {
    setError('')
    try {
      if (!partnerQuery.trim()) {
        setPartner(null)
        setPartnerBalance(null)
        return
      }
      try {
        const p = await api<Partner>(`/api/partners/by-card/${encodeURIComponent(partnerQuery.trim())}`)
        setPartner(p)
        setMessage(`Клієнт: ${p.name}, знижка ${p.discountPercent}%`)
        void loadPartnerBalance(p.id)
      } catch {
        const list = await api<Partner[]>(`/api/partners?kind=1&q=${encodeURIComponent(partnerQuery)}`)
        if (!list[0]) throw new Error('Клієнта не знайдено')
        setPartner(list[0])
        setMessage(`Клієнт: ${list[0].name}`)
        void loadPartnerBalance(list[0].id)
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

  // Wave 41: deep-links ?close=1 & ?mode=return
  useEffect(() => {
    if (searchParams.get('mode') === 'return') setPosMode('return')
  }, [searchParams])

  useEffect(() => {
    if (searchParams.get('close') !== '1' || !shift) return
    const t = window.setTimeout(() => {
      void closeShift()
    }, 400)
    return () => window.clearTimeout(t)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [searchParams, shift?.id])

  async function closeShift() {
    if (!shift) return
    try {
      const report = await api<Record<string, unknown>>(`/api/cash/shift/${shift.id}/report`)
      setShiftReport(report)
      // Wave 41: confirm with summary before close
      const ok = await confirmDialog({
        title: 'Закрити касову зміну (Z)?',
        body: `Чеків: ${report.salesCount ?? '—'} · Готівка: ${report.salesCash ?? report.cash ?? '—'} · Картка: ${report.salesCard ?? report.card ?? '—'}`,
        confirmLabel: 'Закрити зміну',
        danger: true,
      })
      if (!ok) {
        setMessage('Закриття скасовано · Z-звіт показано нижче')
        return
      }
      await api(`/api/cash/shift/${shift.id}/close`, {
        method: 'POST',
        body: JSON.stringify({ closingCash: Number(report.salesCash ?? report.cash ?? 0) }),
      })
      setShift(null)
      setMessage('Зміну закрито (Z-звіт нижче)')
      try {
        const prev = JSON.parse(localStorage.getItem('sft_day_wizard') || '{}') as {
          day?: string
          steps?: Record<string, boolean>
        }
        localStorage.setItem(
          'sft_day_wizard',
          JSON.stringify({
            day: new Date().toISOString().slice(0, 10),
            steps: { ...(prev.steps || {}), close: true },
          }),
        )
      } catch {
        /* ignore */
      }
    } catch (err) {
      reportError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  async function showXReport() {
    if (!shift) return
    try {
      setShiftReport(await api(`/api/cash/shift/${shift.id}/report`))
      await refreshLiveSummary()
    } catch (err) {
      reportError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  /** Wave 50: copy Z/close-pack text to clipboard. */
  async function copyClosePack() {
    if (!shift) return
    try {
      const pack = await api<{ text: string; marginPercent?: number }>(
        `/api/cash/shift/${shift.id}/close-pack`,
      )
      await navigator.clipboard.writeText(pack.text)
      setMessage(
        pack.marginPercent != null
          ? `Z-підсумок у буфері · маржа ${pack.marginPercent}%`
          : 'Z-підсумок скопійовано',
      )
      track('pos.close_pack_copy')
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Не вдалося сформувати Z-текст')
    }
  }

  /** Wave 47: live shift KPIs */
  async function refreshLiveSummary() {
    if (!shift?.id) {
      setLiveSummary(null)
      return
    }
    try {
      const s = await api<{
        salesCount: number
        salesCash: number
        salesCard: number
        netSales: number
        avgCheck: number
        expectedCash: number
        topProducts?: { name: string; qty: number; revenue: number }[]
      }>(`/api/cash/shift/${shift.id}/live-summary`)
      setLiveSummary(s)
    } catch {
      setLiveSummary(null)
    }
  }

  async function submitCashMove() {
    if (!centerId || cashMoveAmount <= 0) {
      reportError('Вкажіть суму > 0')
      return
    }
    const amount = cashMoveAmount
    const kind = cashMoveKind
    try {
      await api('/api/pos/cash-move', {
        method: 'POST',
        body: JSON.stringify({
          accountingCenterId: centerId,
          kind,
          amount,
          description: cashMoveNote || `POS ${kind}`,
        }),
      })
      setMessage(
        kind === 'in'
          ? `Внесення ${amount.toFixed(2)} ₴`
          : kind === 'collection'
            ? `Інкасація ${amount.toFixed(2)} ₴`
            : `Видача ${amount.toFixed(2)} ₴`,
      )
      setCashMoveAmount(0)
      setCashMoveNote('')
      track('pos.cash_move', { kind, amount })
      await refreshLiveSummary()
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Помилка касової операції')
    }
  }

  /** Wave 49: preview gift certificate balance. */
  async function lookupGiftCert() {
    const code = giftCode.trim()
    if (!code) {
      reportError('Введіть код сертифіката')
      return
    }
    try {
      const r = await api<{
        usable: boolean
        balance: number
        message: string
      }>(`/api/pos/gift-cert/${encodeURIComponent(code)}`)
      setGiftInfo({ usable: r.usable, balance: r.balance, message: r.message })
      if (r.usable) {
        const pay = Math.min(r.balance, totalBeforePay)
        setGiftPay(pay)
        setMessage(r.message)
      } else {
        setGiftPay(0)
        reportError(r.message || 'Сертифікат недоступний')
      }
      track('pos.gift_lookup', { usable: r.usable })
    } catch (e) {
      setGiftInfo(null)
      reportError(e instanceof Error ? e.message : 'Сертифікат не знайдено')
    }
  }

  async function saveShiftNote() {
    if (!shift?.id) return
    try {
      await api(`/api/cash/shift/${shift.id}/note`, {
        method: 'PUT',
        body: JSON.stringify({ note: shiftNote }),
      })
      setMessage('Нотатку зміни збережено')
      track('pos.shift_note_save')
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Не вдалося зберегти нотатку')
    }
  }

  /** Wave 51: apply promo to cart lines. */
  async function applyPromo(promoId?: string) {
    if (cart.length === 0) return
    try {
      const res = await api<{
        promoName?: string
        lines: { productId: string; price: number; discountPercent: number; promoName?: string }[]
      }>('/api/pos/promos/apply', {
        method: 'POST',
        body: JSON.stringify({
          promoId: promoId || null,
          lines: cart.map((l) => ({
            productId: l.productId,
            quantity: l.quantity,
            price: l.price,
            discountPercent: l.discountPercent,
          })),
        }),
      })
      const map = new Map(res.lines.map((l) => [l.productId, l]))
      setCart((prev) =>
        prev.map((l) => {
          const n = map.get(l.productId)
          if (!n) return l
          return {
            ...l,
            price: n.price,
            discountPercent: n.discountPercent,
          }
        }),
      )
      setMessage(res.promoName ? `Акція: ${res.promoName}` : 'Акції застосовано')
      track('pos.promo_apply', { id: promoId })
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Акція не застосувалась')
    }
  }

  async function processOfflineQueue() {
    try {
      await api('/api/offline/process', { method: 'POST' })
      const st = await api<{ pending: number; failed: number }>('/api/offline/stats')
      setOfflineServer({ pending: st.pending, failed: st.failed })
      setMessage(`Офлайн-черга: pending ${st.pending}, failed ${st.failed}`)
      track('pos.offline_process')
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Обробка черги не вдалася')
    }
  }

  async function holdCheck() {
    if (cart.length === 0) return
    const label = `POS ${new Date().toLocaleTimeString('uk-UA')}`
    const item: HeldCheck = {
      id: crypto.randomUUID(),
      lines: cart,
      partner,
      at: new Date().toISOString(),
      label,
    }
    persistHeld([item, ...held].slice(0, 10))
    try {
      const res = await api<{ id: string }>('/api/pos/held', {
        method: 'POST',
        body: JSON.stringify({
          clientKey: item.id,
          warehouseId,
          partnerId: partner?.id ?? null,
          label,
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

  async function renameHeld(id: string) {
    const item = held.find((h) => h.id === id)
    if (!item) return
    const next = window.prompt('Назва відкладеного чека', item.label || '')
    if (next == null) return
    const label = next.trim()
    try {
      await api(`/api/pos/held/${id}`, {
        method: 'PATCH',
        body: JSON.stringify({ label }),
      })
    } catch {
      /* local ok */
    }
    persistHeld(held.map((h) => (h.id === id ? { ...h, label } : h)))
    setMessage(label ? `Назва: ${label}` : 'Назву скинуто')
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

  async function reprintLast() {
    if (!lastSaleId) {
      reportError('Немає останнього чека для передруку')
      return
    }
    track('pos.reprint_last', { id: lastSaleId })
    setMessage(`Передрук ${lastSaleNumber || lastSaleId.slice(0, 8)}…`)
    await printReceipt(lastSaleId)
  }

  async function pinToQuick(p: { productId: string; name: string; barcode?: string; price: number }) {
    const product: Product = {
      id: p.productId,
      name: p.name,
      barcode: p.barcode,
      retailPrice: p.price,
      purchasePrice: 0,
      unit: 'шт',
      isActive: true,
      isService: false,
    }
    addQuick(product)
    // persist to server for station
    try {
      const station = stationCode || 'default'
      const next = [p.productId, ...quickIds.filter((id) => id !== p.productId)].slice(0, 12)
      await api(`/api/pos/quick-items?stationCode=${encodeURIComponent(station)}`, {
        method: 'PUT',
        body: JSON.stringify({ productIds: next }),
      })
      // Wave 52: also toggle user favorites
      const fav = await api<{ favorited: boolean; productIds: string[] }>(
        `/api/pos/favorites/${p.productId}/toggle`,
        { method: 'POST' },
      )
      if (fav.favorited) {
        setFavorites((prev) => {
          if (prev.some((x) => x.id === p.productId)) return prev
          return [product, ...prev].slice(0, 24)
        })
      } else {
        setFavorites((prev) => prev.filter((x) => x.id !== p.productId))
      }
      setMessage(`★ ${p.name} у швидких / обраному`)
      track('pos.pin_quick', { id: p.productId })
    } catch {
      setMessage(`★ ${p.name} (локально)`)
    }
  }

  async function shareLastReceipt() {
    if (!lastSaleId) {
      reportError('Немає останнього чека')
      return
    }
    try {
      const res = await api<{ text: string; number?: string }>(
        `/api/print/receipt/${lastSaleId}/share-text`,
      )
      await navigator.clipboard.writeText(res.text)
      setMessage(`Чек ${res.number || ''} скопійовано`)
      track('pos.receipt_share')
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Не вдалося скопіювати чек')
    }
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

  async function lookupReturnSales() {
    try {
      const hits = await api<typeof returnHits>(
        `/api/pos/sale-lookup?number=${encodeURIComponent(returnNumber)}&take=15`,
      )
      setReturnHits(hits)
      if (hits.length === 1) loadReturnSale(hits[0])
      else if (!hits.length) reportError('Чек не знайдено')
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Пошук не вдався')
    }
  }

  function loadReturnSale(hit: (typeof returnHits)[0]) {
    setReturnSaleId(hit.id)
    setCart(
      hit.lines.map((l) => ({
        productId: l.productId,
        name: l.productName || 'Товар',
        barcode: l.barcode,
        price: l.price,
        quantity: l.quantity,
        discountPercent: l.discountPercent || 0,
      })),
    )
    setMessage(`Повернення по ${hit.number}`)
    setPosMode('return')
  }

  async function submitReturn() {
    const saleId = returnSaleId || lastSaleId
    if (!saleId) {
      reportError('Вкажіть чек для повернення (пошук за номером)')
      return
    }
    if (!cart.length) {
      reportError('Немає рядків для повернення')
      return
    }
    try {
      const doc = await api<Doc>(`/api/documents/sales/${saleId}/return`, {
        method: 'POST',
        body: JSON.stringify({
          cashShiftId: shift?.id ?? null,
          reason: returnReason || null,
          lines: cart.map((l) => ({
            productId: l.productId,
            quantity: l.quantity,
            price: l.price,
            purchasePrice: 0,
            discountPercent: l.discountPercent,
          })),
        }),
      })
      setMessage(`Повернення ${doc.number}${returnReason ? ` · ${returnReason}` : ''}`)
      setCart([])
      setReturnSaleId(null)
      setReturnHits([])
      setReturnReason('')
      setPosMode('sale')
      track('pos.return', { reason: returnReason || 'none' })
    } catch (e) {
      reportError(e instanceof Error ? e.message : 'Помилка')
    }
  }

  /** Wave 44: lines where cart qty exceeds available stock. */
  function overstockLines() {
    if (posMode === 'return') return [] as { name: string; qty: number; available: number }[]
    return cart
      .map((l) => {
        const available = stockByProduct[l.productId]
        if (available === undefined) return null
        if (l.quantity <= available) return null
        return { name: l.name, qty: l.quantity, available }
      })
      .filter((x): x is { name: string; qty: number; available: number } => !!x)
  }

  function openPayDrawer(method: 'cash' | 'card' | 'mixed') {
    if (cart.length === 0) return
    if (posMode === 'return') {
      void submitReturn()
      return
    }
    if (!shift) {
      reportError('Спочатку відкрийте касову зміну')
      return
    }
    setPayDrawer(method)
    setPayCashInput(method === 'cash' ? total : paidCash || 0)
    if (method === 'mixed') {
      setPaidCash(paidCash || Math.round(total / 2))
      setPaidCard(Math.max(0, total - (paidCash || Math.round(total / 2))))
    }
    track('pos.pay_drawer_open', { method })
  }

  async function confirmPayDrawer() {
    if (!payDrawer) return
    const over = overstockLines()
    if (over.length > 0) {
      const lines = over
        .slice(0, 5)
        .map((o) => `• ${o.name}: ${o.qty} (є ${o.available})`)
        .join('\n')
      const ok = await confirmDialog({
        title: 'Недостатньо залишку',
        body: `У кошику більше, ніж є на складі:\n${lines}\n\nПродовжити оплату?`,
        confirmLabel: 'Оплатити все одно',
        danger: true,
      })
      if (!ok) return
      track('pos.overstock_pay_confirm', { count: over.length })
    }
    if (payDrawer === 'cash') {
      setPaidCash(payCashInput)
      setPaidCard(0)
    }
    const method = payDrawer
    setPayDrawer(null)
    await checkout(method)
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
        cash = payCashInput > 0 ? payCashInput : total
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
          comment: saleComment.trim() || null,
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
      track('pos.pay_success', { method, amount: doc.totalAmount })
      setLastReceipt({
        lines: cart.map((l) => ({
          name: l.name,
          qty: l.quantity,
          sum: l.price * l.quantity * (1 - l.discountPercent / 100),
        })),
        total: doc.totalAmount,
      })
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
      setLastSaleNumber(doc.number)
      try {
        sessionStorage.setItem('sft_last_sale_id', doc.id)
        sessionStorage.setItem('sft_last_sale_no', doc.number)
      } catch {
        /* */
      }
      void refreshLiveSummary()
      setCart([])
      setSaleComment('')
      setPaidCash(0)
      setPaidCard(0)
      setUseBonus(0)
      setGiftPay(0)
      setGiftCode('')
      setGiftInfo(null)
      setPartner(null)
      setPartnerQuery('')
      setPartnerBalance(null)
      // customer display
      fetch('http://127.0.0.1:5088/display', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ total: doc.totalAmount, thankYou: true }),
      }).catch(() => {})
      await printReceipt(doc.id)
    } catch (err) {
      track('pos.pay_error', { method })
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
              <span className="muted">
                F2 товар · F3 клієнт · F6 ваги · F7 термінал · F8 готівка · F9 відкл. · F10 картка · F12 офлайн · 5* qty · Ctrl+Shift+P
              </span>
            </p>
            <div className="filter-chips" data-testid="pos-mode" style={{ marginTop: 6 }}>
              <button
                type="button"
                className={`chip${posMode === 'sale' ? ' active' : ''}`}
                onClick={() => {
                  setPosMode('sale')
                  setReturnSaleId(null)
                }}
              >
                Продаж
              </button>
              <button
                type="button"
                className={`chip${posMode === 'return' ? ' active' : ''}`}
                onClick={() => setPosMode('return')}
              >
                Повернення
              </button>
            </div>
            {posMode === 'return' && (
              <div className="toolbar" data-testid="pos-return-lookup" style={{ marginTop: 8 }}>
                <input
                  placeholder="№ чека / фіскальний"
                  value={returnNumber}
                  onChange={(e) => setReturnNumber(e.target.value)}
                  onKeyDown={(e) => e.key === 'Enter' && (e.preventDefault(), void lookupReturnSales())}
                  data-testid="pos-return-number"
                />
                <button className="btn btn-ghost" type="button" onClick={() => void lookupReturnSales()}>
                  Знайти чек
                </button>
                {returnHits.slice(0, 5).map((h) => (
                  <button
                    key={h.id}
                    type="button"
                    className="btn btn-ghost"
                    data-testid="pos-return-hit"
                    onClick={() => loadReturnSale(h)}
                  >
                    {h.number} · {h.totalAmount.toFixed(2)}
                  </button>
                ))}
                {recentSales.length > 0 && (
                  <div className="filter-chips" data-testid="pos-recent-sales" style={{ width: '100%', marginTop: 4 }}>
                    {recentSales.map((s) => (
                      <button
                        key={s.id}
                        type="button"
                        className="chip"
                        onClick={() => {
                          setReturnNumber(s.number)
                          void api<typeof returnHits>(
                            `/api/pos/sale-lookup?number=${encodeURIComponent(s.number)}&take=1`,
                          ).then((hits) => {
                            if (hits[0]) loadReturnSale(hits[0])
                          })
                        }}
                      >
                        {s.number} · {s.totalAmount.toFixed(0)}
                      </button>
                    ))}
                  </div>
                )}
                {returnReasons.length > 0 && (
                  <div
                    className="filter-chips"
                    data-testid="pos-return-reasons"
                    style={{ width: '100%', marginTop: 6 }}
                  >
                    <span className="muted" style={{ fontSize: '0.8rem' }}>
                      Причина:
                    </span>
                    {returnReasons.map((r) => (
                      <button
                        key={r}
                        type="button"
                        className={`chip${returnReason === r ? ' active' : ''}`}
                        onClick={() => setReturnReason(returnReason === r ? '' : r)}
                      >
                        {r}
                      </button>
                    ))}
                  </div>
                )}
              </div>
            )}
            <div className="pos-status-row">
              <div
                className={`pos-net-chip${online ? ' online' : ' offline'}`}
                title={online ? 'Онлайн' : 'Офлайн — продажі в локальну чергу (F12)'}
              >
                {online ? '● Онлайн' : '○ Офлайн'}
                {offlineQueueLen > 0 ? ` · черга ${offlineQueueLen}` : ''}
              </div>
              <button
                type="button"
                className="pos-station-chip"
                data-testid="pos-station-chip"
                title="Код каси (sft_station_code) — швидкі товари / станції"
                onClick={() => {
                  const cur = localStorage.getItem('sft_station_code') || 'default'
                  const next = window.prompt('Код касової станції', cur)
                  if (next == null) return
                  const code = next.trim() || 'default'
                  localStorage.setItem('sft_station_code', code)
                  setStationCode(code)
                  track('pos.station_set', { code })
                }}
              >
                🖥 {stationCode}
              </button>
              <div
                className={`pos-fiscal-chip pos-fiscal-${fiscalChip.mode}${fiscalChip.lastError ? ' pos-fiscal-err' : ''}`}
                title={fiscalChip.lastError || fiscalLabel}
              >
                {fiscalLabel}
                {fiscalChip.lastError ? ` · ${fiscalChip.lastError.slice(0, 80)}` : ''}
              </div>
            </div>
          </div>
          <div className="pos-shift-actions">
            {user?.roleCode !== 'cashier' && (
              <button
                className="btn btn-ghost"
                type="button"
                onClick={() => navigate('/')}
                title="Вийти з повноекранної каси"
              >
                Офіс
              </button>
            )}
            {getStationPinSet() && (
              <button
                className="btn btn-ghost"
                type="button"
                data-testid="pos-lock"
                onClick={() => requestSoftLock()}
                title="PIN блокування каси"
              >
                🔒
              </button>
            )}
            {!shift ? (
              <button className="btn btn-primary" type="button" onClick={openShift} data-testid="pos-open-shift">
                Відкрити зміну
              </button>
            ) : (
              <>
                <button className="btn btn-ghost" type="button" onClick={showXReport} data-testid="pos-x-report">
                  X-звіт
                </button>
                <button
                  className="btn btn-ghost"
                  type="button"
                  data-testid="pos-close-pack"
                  title="Скопіювати Z-підсумок у буфер"
                  onClick={() => void copyClosePack()}
                >
                  Z-текст
                </button>
                <button className="btn btn-ghost" type="button" onClick={closeShift} data-testid="pos-close-shift">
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

        <div className="pos-live-region" aria-live="polite" aria-atomic="true" data-testid="pos-live">
          {periodStatus?.lockedToday && (
            <div className="error-box" role="alert" data-testid="pos-period-lock">
              {periodStatus.message}
            </div>
          )}
          {error && (
            <div className="error-box" role="alert">
              {error}
            </div>
          )}
          {message && !error && <div className="pos-msg">{message}</div>}
        </div>

        {!online && (
          <div className="pos-offline-banner" role="status" data-testid="pos-offline-banner">
            <strong>○ Офлайн</strong>
            <span>
              Продажі — у локальну чергу (F12)
              {offlineQueueLen > 0 ? ` · у черзі ${offlineQueueLen}` : ''}
            </span>
          </div>
        )}

        {held.length > 0 && (
          <div className="pos-held-tabs" data-testid="pos-held-tabs">
            {held.map((h) => (
              <span key={h.id} style={{ display: 'inline-flex', alignItems: 'center', gap: 2 }}>
                <button
                  className="pos-held-tab"
                  type="button"
                  onClick={() => restoreHeld(h.id)}
                  title={h.label || 'Відновити'}
                >
                  {h.label || new Date(h.at).toLocaleTimeString('uk-UA')} · {h.lines.length}
                </button>
                <button
                  type="button"
                  className="btn btn-ghost"
                  style={{ fontSize: '0.75rem', padding: '2px 6px' }}
                  data-testid="pos-held-rename"
                  title="Перейменувати"
                  onClick={() => void renameHeld(h.id)}
                >
                  ✎
                </button>
              </span>
            ))}
            <button
              type="button"
              className="btn btn-ghost"
              data-testid="pos-held-clear"
              style={{ fontSize: '0.8rem' }}
              onClick={async () => {
                const ok = await confirmDialog({
                  title: 'Очистити відкладені?',
                  body: `Буде видалено ${held.length} чек(ів) (локально + сервер).`,
                  confirmLabel: 'Очистити',
                  danger: true,
                })
                if (!ok) return
                try {
                  await api('/api/pos/held', { method: 'DELETE' })
                } catch {
                  /* local still */
                }
                persistHeld([])
                setMessage('Відкладені очищено')
              }}
            >
              Очистити
            </button>
          </div>
        )}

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
          <button
            className="btn btn-ghost"
            type="button"
            data-testid="pos-partner-quick"
            title="Швидко створити клієнта"
            onClick={async () => {
              const name = window.prompt('Новий клієнт (імʼя)', partnerQuery || '')
              if (!name?.trim()) return
              try {
                const p = await api<Partner>('/api/partners/quick', {
                  method: 'POST',
                  body: JSON.stringify({ name: name.trim() }),
                })
                setPartner(p)
                setPartnerQuery(p.name)
                setMessage(`Клієнт: ${p.name}`)
                void loadPartnerBalance(p.id)
                track('pos.partner_quick', { id: p.id })
              } catch (e) {
                reportError(e instanceof Error ? e.message : 'Не вдалося створити')
              }
            }}
          >
            +Клієнт
          </button>
          {partner && (
            <span className="badge badge-ok" data-testid="pos-partner-badge">
              {partner.name} · −{partner.discountPercent}%
              {partnerBalance && partnerBalance.receivable > 0 && (
                <span data-testid="pos-partner-debt" title="Дебіторка (незакриті рахунки)">
                  {' '}
                  · борг {partnerBalance.receivable.toFixed(2)}
                </span>
              )}
              {partnerBalance && partnerBalance.bonusBalance > 0 && (
                <span className="muted" data-testid="pos-partner-bonus">
                  {' '}
                  · бонус {partnerBalance.bonusBalance.toFixed(0)}
                </span>
              )}
            </span>
          )}
          <button className="btn btn-ghost" type="button" onClick={() => setShowSearch(true)}>
            F2 Пошук
          </button>
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => {
              setShowNumpad((v) => {
                localStorage.setItem('sft_pos_numpad', v ? '0' : '1')
                return !v
              })
            }}
          >
            {showNumpad ? 'Сховати pad' : 'Numpad'}
          </button>
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => {
              setSoundsOn((v) => {
                localStorage.setItem('sft_pos_sounds', v ? '0' : '1')
                return !v
              })
            }}
            data-testid="pos-sounds"
          >
            {soundsOn ? '🔊' : '🔇'}
          </button>
          <button
            className="btn btn-ghost"
            type="button"
            data-testid="pos-customer-display"
            title="Дисплей покупця (агент)"
            onClick={() => {
              setCustomerDisplayOn((v) => {
                localStorage.setItem('sft_customer_display', v ? '0' : '1')
                return !v
              })
            }}
          >
            {customerDisplayOn ? 'Дисплей ●' : 'Дисплей ○'}
          </button>
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => setCameraOn((v) => !v)}
            data-testid="pos-camera"
          >
            {cameraOn ? 'Камера off' : 'Камера'}
          </button>
          {lastSaleId && (
            <>
              <button
                className="btn btn-ghost"
                type="button"
                onClick={() => setShowPrintPreview(true)}
                data-testid="pos-print-preview"
              >
                <IconPrinter size={16} /> Перегляд
              </button>
              <button
                className="btn btn-ghost"
                type="button"
                data-testid="pos-reprint-last"
                title="Ctrl+Shift+P"
                onClick={() => void reprintLast()}
              >
                Передрук {lastSaleNumber ? lastSaleNumber : ''}
              </button>
              <button
                className="btn btn-ghost"
                type="button"
                data-testid="pos-share-receipt"
                title="Скопіювати текст чека"
                onClick={() => void shareLastReceipt()}
              >
                Поділитись
              </button>
              <button className="btn btn-danger" type="button" onClick={returnLast}>
                Повернути чек
              </button>
            </>
          )}
        </div>

        <div className="toolbar" style={{ marginBottom: 6 }}>
          <input
            type="text"
            data-testid="pos-sale-comment"
            placeholder="Коментар до чека (опційно)"
            value={saleComment}
            onChange={(e) => setSaleComment(e.target.value)}
            style={{ flex: 1, minWidth: 160 }}
            maxLength={200}
          />
        </div>

        <form className="pos-scan" onSubmit={onScanSubmit}>
          <input
            ref={scanRef}
            value={scan}
            onChange={(e) => setScan(e.target.value)}
            placeholder="Скануйте штрихкод або введіть назву / артикул (Enter)"
            autoFocus
            data-testid="pos-scan"
          />
          <button className="btn btn-primary" type="submit" data-testid="pos-add">
            Додати
          </button>
        </form>

        {cameraOn && (
          <div className="card" data-testid="pos-camera-panel" style={{ marginBottom: 8 }}>
            <strong>Камера-сканер</strong>
            <p className="muted" style={{ fontSize: '0.85rem' }}>
              Підтримується BarcodeDetector (Chrome/Android). Дозвольте камеру в браузері.
            </p>
            <video
              id="pos-camera-video"
              autoPlay
              playsInline
              muted
              style={{ width: '100%', maxHeight: 180, background: '#000', borderRadius: 8 }}
              ref={(el) => {
                if (!el || !cameraOn) return
                if (el.dataset.started) return
                el.dataset.started = '1'
                void (async () => {
                  try {
                    const stream = await navigator.mediaDevices.getUserMedia({
                      video: { facingMode: 'environment' },
                    })
                    el.srcObject = stream
                    const BD = (window as unknown as { BarcodeDetector?: new (o: { formats: string[] }) => { detect: (s: ImageBitmapSource) => Promise<{ rawValue: string }[]> } }).BarcodeDetector
                    if (!BD) {
                      setMessage('BarcodeDetector недоступний — вводьте штрихкод вручну')
                      return
                    }
                    const det = new BD({ formats: ['ean_13', 'ean_8', 'code_128', 'qr_code'] })
                    const tick = async () => {
                      if (!el.isConnected || !cameraOn) {
                        stream.getTracks().forEach((t) => t.stop())
                        return
                      }
                      try {
                        const codes = await det.detect(el)
                        if (codes[0]?.rawValue) {
                          setScan(codes[0].rawValue)
                          setMessage(`Скан: ${codes[0].rawValue}`)
                          const p = await api<Product>(
                            `/api/products/by-barcode/${encodeURIComponent(codes[0].rawValue)}`,
                          ).catch(() => null)
                          if (p) addProduct(p)
                        }
                      } catch {
                        /* frame skip */
                      }
                      requestAnimationFrame(() => void tick())
                    }
                    void tick()
                  } catch {
                    setError('Немає доступу до камери')
                  }
                })()
              }}
            />
          </div>
        )}

        {(favorites.length > 0 || quickProducts.length > 0) && (
          <div className="pos-quick" data-testid="pos-quick-items">
            {favorites.map((p) => (
              <button
                key={`fav-${p.id}`}
                type="button"
                className="btn btn-ghost pos-quick-btn"
                data-testid="pos-favorite-item"
                onClick={() => addProduct(p)}
                title="Обране"
              >
                ★ {p.name.slice(0, 16)}
                <span className="money muted" style={{ fontSize: '0.75rem' }}>
                  {p.retailPrice.toFixed(0)}
                </span>
              </button>
            ))}
            {quickProducts
              .filter((p) => !favorites.some((f) => f.id === p.id))
              .map((p) => (
                <button
                  key={p.id}
                  type="button"
                  className="btn btn-ghost pos-quick-btn"
                  onClick={() => addProduct(p)}
                >
                  {p.name.slice(0, 18)}
                  <span className="money muted" style={{ fontSize: '0.75rem' }}>
                    {p.retailPrice.toFixed(0)}
                  </span>
                </button>
              ))}
          </div>
        )}

        {promos.length > 0 && cart.length > 0 && (
          <div className="filter-chips" data-testid="pos-promos" style={{ marginBottom: 6 }}>
            <span className="muted" style={{ fontSize: '0.8rem', marginRight: 4 }}>
              Акції:
            </span>
            {promos.slice(0, 6).map((p) => (
              <button
                key={p.id}
                type="button"
                className="chip"
                data-testid="pos-promo-chip"
                onClick={() => void applyPromo(p.id)}
                title={p.kind === 1 ? `−${p.value}%` : `−${p.value}`}
              >
                {p.name}
              </button>
            ))}
            <button type="button" className="chip" onClick={() => void applyPromo()}>
              Краща
            </button>
          </div>
        )}

        <div className="pos-cart card" style={{ padding: 0 }} data-testid="pos-cart">
          {cart.length === 0 ? (
            <EmptyState
              title="Чек порожній"
              description="Відскануйте штрихкод або F2 — пошук за назвою"
            />
          ) : (
            <ul className="pos-cart-list">
              {cart.map((l) => {
                const lineSum = l.price * l.quantity * (1 - l.discountPercent / 100)
                return (
                  <li key={l.productId} className="pos-cart-line">
                    <div className="pos-cart-main">
                      <div className="pos-cart-name">{l.name}</div>
                      <div className="muted pos-cart-meta">
                        {l.barcode || '—'} · {l.price.toFixed(2)} ₴
                        {l.discountPercent > 0 ? ` · −${l.discountPercent}%` : ''}
                        {stockByProduct[l.productId] != null && (
                          <span
                            data-testid="pos-line-stock"
                            style={{
                              marginLeft: 6,
                              color:
                                stockByProduct[l.productId] < l.quantity
                                  ? 'var(--danger)'
                                  : 'var(--text-muted)',
                            }}
                          >
                            · зал. {stockByProduct[l.productId]}
                          </span>
                        )}
                      </div>
                      <label className="muted" style={{ fontSize: '0.75rem', display: 'flex', gap: 4, alignItems: 'center' }}>
                        Знижка %
                        <input
                          type="number"
                          min={0}
                          max={100}
                          step={1}
                          className="pos-qty-input money"
                          style={{ width: 56 }}
                          data-testid="pos-line-discount"
                          value={l.discountPercent}
                          onChange={(e) => {
                            const v = Math.min(100, Math.max(0, Number(e.target.value) || 0))
                            setCart((prev) =>
                              prev.map((x) =>
                                x.productId === l.productId ? { ...x, discountPercent: v } : x,
                              ),
                            )
                          }}
                        />
                      </label>
                    </div>
                    <div className="pos-qty-stepper">
                      <button
                        type="button"
                        className="btn btn-ghost btn-icon"
                        aria-label="Менше"
                        onClick={() =>
                          setCart((prev) =>
                            prev
                              .map((x) =>
                                x.productId === l.productId
                                  ? { ...x, quantity: x.quantity - 1 }
                                  : x,
                              )
                              .filter((x) => x.quantity > 0),
                          )
                        }
                      >
                        <IconMinus size={16} />
                      </button>
                      <input
                        type="number"
                        min={0.001}
                        step={1}
                        value={l.quantity}
                        className="pos-qty-input money"
                        onChange={(e) =>
                          setCart((prev) =>
                            prev.map((x) =>
                              x.productId === l.productId
                                ? { ...x, quantity: Number(e.target.value) }
                                : x,
                            ),
                          )
                        }
                      />
                      <button
                        type="button"
                        className="btn btn-ghost btn-icon"
                        aria-label="Більше"
                        onClick={() =>
                          setCart((prev) =>
                            prev.map((x) =>
                              x.productId === l.productId
                                ? { ...x, quantity: x.quantity + 1 }
                                : x,
                            ),
                          )
                        }
                      >
                        <IconPlus size={16} />
                      </button>
                    </div>
                    <div className="pos-cart-sum money">
                      <strong>{lineSum.toFixed(2)}</strong>
                    </div>
                    <button
                      className="btn btn-ghost btn-icon"
                      type="button"
                      data-testid="pos-pin-quick"
                      title="У швидкі товари (★)"
                      aria-label="У швидкі"
                      onClick={() => void pinToQuick(l)}
                    >
                      ★
                    </button>
                    <button
                      className="btn btn-ghost btn-icon"
                      type="button"
                      aria-label="Видалити"
                      onClick={() => setCart((prev) => prev.filter((x) => x.productId !== l.productId))}
                    >
                      <IconX size={16} />
                    </button>
                  </li>
                )
              })}
            </ul>
          )}
        </div>

        {shift && liveSummary && (
          <div className="card" style={{ marginTop: '0.75rem' }} data-testid="pos-live-summary">
            <div className="toolbar" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
              <strong>Зміна зараз</strong>
              <button type="button" className="btn btn-ghost" onClick={() => void refreshLiveSummary()}>
                Оновити
              </button>
            </div>
            <div className="grid-2" style={{ gap: 8, fontSize: '0.9rem' }}>
              <div>
                Чеків: <strong>{liveSummary.salesCount}</strong>
                {liveSummary.avgCheck > 0 && (
                  <span className="muted"> · сер. {liveSummary.avgCheck.toFixed(2)}</span>
                )}
              </div>
              <div className="money">
                Виручка: <strong>{liveSummary.netSales.toFixed(2)}</strong>
              </div>
              <div className="money">
                Готівка: {liveSummary.salesCash.toFixed(2)} · Картка: {liveSummary.salesCard.toFixed(2)}
              </div>
              <div className="money" data-testid="pos-expected-cash">
                Очікувана каса: <strong>{liveSummary.expectedCash.toFixed(2)}</strong>
              </div>
            </div>
            {liveSummary.topProducts && liveSummary.topProducts.length > 0 && (
              <ul style={{ margin: '8px 0 0', paddingLeft: '1.1rem', fontSize: '0.85rem' }}>
                {liveSummary.topProducts.slice(0, 5).map((t, i) => (
                  <li key={i}>
                    {t.name} · {t.qty} · {t.revenue.toFixed(0)} ₴
                  </li>
                ))}
              </ul>
            )}
            <div className="toolbar" style={{ marginTop: 10, flexWrap: 'wrap' }} data-testid="pos-cash-move">
              <select
                value={cashMoveKind}
                onChange={(e) => setCashMoveKind(e.target.value as 'out' | 'collection' | 'in')}
              >
                <option value="out">Видача</option>
                <option value="collection">Інкасація</option>
                <option value="in">Внесення</option>
              </select>
              <input
                type="number"
                min={0}
                step={0.01}
                className="money"
                style={{ width: 100 }}
                placeholder="Сума"
                value={cashMoveAmount || ''}
                onChange={(e) => setCashMoveAmount(Number(e.target.value))}
                data-testid="pos-cash-move-amount"
              />
              <input
                type="text"
                placeholder="Примітка"
                value={cashMoveNote}
                onChange={(e) => setCashMoveNote(e.target.value)}
                style={{ minWidth: 100, flex: 1 }}
              />
              <button type="button" className="btn btn-ghost" onClick={() => void submitCashMove()}>
                Записати
              </button>
            </div>
            <div className="toolbar" style={{ marginTop: 8, flexWrap: 'wrap' }} data-testid="pos-shift-note">
              <input
                type="text"
                placeholder="Нотатка зміни (передача зміни)"
                value={shiftNote}
                onChange={(e) => setShiftNote(e.target.value)}
                maxLength={500}
                style={{ flex: 1, minWidth: 160 }}
                data-testid="pos-shift-note-input"
              />
              <button type="button" className="btn btn-ghost" onClick={() => void saveShiftNote()}>
                Зберегти нотатку
              </button>
            </div>
          </div>
        )}

        {shiftReport && (
          <div className="card" style={{ marginTop: '0.75rem' }} data-testid="pos-shift-report">
            <div className="toolbar" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
              <strong>Звіт зміни (X/Z)</strong>
              <button type="button" className="btn btn-ghost" onClick={() => setShiftReport(null)}>
                Сховати
              </button>
            </div>
            <div className="grid-2" style={{ gap: 8 }}>
              <div>
                <div className="muted" style={{ fontSize: '0.75rem' }}>
                  Чеків / повернень
                </div>
                <div style={{ fontWeight: 700 }}>
                  {String(shiftReport.salesCount ?? '—')} / {String(shiftReport.returnCount ?? '—')}
                </div>
              </div>
              <div>
                <div className="muted" style={{ fontSize: '0.75rem' }}>
                  Виручка
                </div>
                <div style={{ fontWeight: 700 }} className="money">
                  {Number(shiftReport.revenue ?? 0).toFixed(2)} ₴
                </div>
              </div>
              <div>
                <div className="muted" style={{ fontSize: '0.75rem' }}>
                  Готівка
                </div>
                <div className="money">{Number(shiftReport.salesCash ?? 0).toFixed(2)} ₴</div>
              </div>
              <div>
                <div className="muted" style={{ fontSize: '0.75rem' }}>
                  Картка
                </div>
                <div className="money">{Number(shiftReport.salesCard ?? 0).toFixed(2)} ₴</div>
              </div>
              <div>
                <div className="muted" style={{ fontSize: '0.75rem' }}>
                  Повернення
                </div>
                <div className="money">{Number(shiftReport.returnsTotal ?? 0).toFixed(2)} ₴</div>
              </div>
              <div>
                <div className="muted" style={{ fontSize: '0.75rem' }}>
                  Відкриття
                </div>
                <div style={{ fontSize: '0.85rem' }}>
                  {shiftReport.openedAt
                    ? new Date(String(shiftReport.openedAt)).toLocaleString('uk-UA')
                    : '—'}
                </div>
              </div>
            </div>
            <details style={{ marginTop: 10 }}>
              <summary className="muted" style={{ cursor: 'pointer', fontSize: '0.85rem' }}>
                JSON
              </summary>
              <pre style={{ margin: '0.5rem 0 0', fontSize: '0.75rem', color: 'var(--text-muted)' }}>
                {JSON.stringify(shiftReport, null, 2)}
              </pre>
            </details>
          </div>
        )}
      </div>

      <aside className="pos-side card" data-testid="pos-pay-panel">
        <div className="pos-side-sticky">
          <div className="pos-total-label">До сплати</div>
          <div className="pos-total money" data-testid="pos-total">
            {total.toFixed(2)} ₴
          </div>
          {cart.length > 0 && cartMargin.cost > 0 && (
            <div className="muted" style={{ fontSize: '0.8rem' }} data-testid="pos-cart-margin">
              Маржа ≈ {cartMargin.profit.toFixed(2)} ₴ ({cartMargin.marginPercent}%)
            </div>
          )}
          {partnerDiscount > 0 && (
            <div className="muted" style={{ fontSize: '0.85rem' }}>
              Знижка клієнта {partnerDiscount}%
            </div>
          )}

          {weight != null && <div className="muted">Вага: {weight} кг</div>}
          {fiscalInfo && <div className="pos-msg">{fiscalInfo}</div>}

          <button
            className="btn btn-success btn-xl pos-pay-btn"
            type="button"
            disabled={busy || cart.length === 0}
            onClick={() => openPayDrawer('cash')}
            data-testid="pos-pay-cash"
          >
            <IconCash size={20} /> Готівка (F8)
          </button>
          <button
            className="btn btn-primary btn-xl pos-pay-btn"
            type="button"
            disabled={busy || cart.length === 0}
            onClick={() => payTerminal()}
            data-testid="pos-pay-card"
          >
            Термінал / Картка
          </button>
          <button
            className="btn btn-ghost btn-lg pos-pay-btn"
            type="button"
            disabled={busy || cart.length === 0}
            onClick={() => openPayDrawer('mixed')}
          >
            Змішана
          </button>
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => openPayDrawer('card')}
            disabled={busy || cart.length === 0}
            data-testid="pos-pay-card-direct"
          >
            Картка без терміналу (F10)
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
                <span className="muted">Бонуси (списати)</span>
                <input type="number" value={useBonus} onChange={(e) => setUseBonus(Number(e.target.value))} />
              </label>
              <label className="field">
                <span className="muted">Сертифікат код</span>
                <div className="toolbar" style={{ gap: 6 }}>
                  <input
                    value={giftCode}
                    onChange={(e) => {
                      setGiftCode(e.target.value)
                      setGiftInfo(null)
                    }}
                    placeholder="GC-DEMO-1000"
                    data-testid="pos-gift-code"
                    style={{ flex: 1 }}
                  />
                  <button
                    type="button"
                    className="btn btn-ghost"
                    data-testid="pos-gift-lookup"
                    onClick={() => void lookupGiftCert()}
                  >
                    Перевірити
                  </button>
                </div>
                {giftInfo && (
                  <span
                    className={giftInfo.usable ? 'muted' : 'error-box'}
                    data-testid="pos-gift-info"
                    style={{ fontSize: '0.85rem', display: 'block', marginTop: 4 }}
                  >
                    {giftInfo.message}
                    {giftInfo.usable ? ` · спишемо ${giftPay.toFixed(2)}` : ''}
                  </span>
                )}
              </label>
              <label className="field">
                <span className="muted">Сертифікат ₴</span>
                <input
                  type="number"
                  value={giftPay}
                  onChange={(e) => setGiftPay(Number(e.target.value))}
                  data-testid="pos-gift-pay"
                />
              </label>
              <button className="btn btn-ghost" type="button" onClick={readWeight}>
                Ваги
              </button>
              <button className="btn btn-ghost" type="button" onClick={enqueueOffline} disabled={cart.length === 0}>
                Офлайн-черга
              </button>
              <button
                className="btn btn-ghost"
                type="button"
                data-testid="pos-offline-process"
                onClick={() => void processOfflineQueue()}
              >
                Обробити offline
                {offlineServer && (offlineServer.pending > 0 || offlineServer.failed > 0)
                  ? ` (${offlineServer.pending}/${offlineServer.failed})`
                  : ''}
              </button>
            </>
          )}

          {showNumpad && (
            <div className="pos-numpad" data-testid="pos-numpad">
              {['1', '2', '3', '4', '5', '6', '7', '8', '9', 'C', '0', '⌫'].map((k) => (
                <button
                  key={k}
                  type="button"
                  className="btn btn-ghost pos-numpad-key"
                  onClick={() => {
                    if (k === 'C') setScan('')
                    else if (k === '⌫') setScan((s) => s.slice(0, -1))
                    else setScan((s) => s + k)
                    scanRef.current?.focus()
                  }}
                >
                  {k}
                </button>
              ))}
            </div>
          )}
        </div>
      </aside>

      {payDrawer && (
        <div
          className="pos-modal"
          role="dialog"
          aria-modal="true"
          aria-labelledby="pos-pay-title"
          onClick={() => setPayDrawer(null)}
          data-testid="pos-pay-drawer"
        >
          <div className="pos-modal-card pos-pay-drawer-card" ref={payModalRef} onClick={(e) => e.stopPropagation()}>
            <h3 id="pos-pay-title" style={{ marginTop: 0 }}>
              {payDrawer === 'cash' ? 'Готівка' : payDrawer === 'card' ? 'Картка' : 'Змішана оплата'}
            </h3>
            <div className="pos-total money" style={{ fontSize: '2rem' }}>
              {total.toFixed(2)} ₴
            </div>
            {payDrawer === 'cash' && (
              <>
                <div className="filter-chips" data-testid="pos-denominations" style={{ marginBottom: 8 }}>
                  <button type="button" className="chip active" onClick={() => setPayCashInput(total)}>
                    Без решти
                  </button>
                  {[50, 100, 200, 500, 1000].map((n) => (
                    <button key={n} type="button" className="chip" onClick={() => setPayCashInput(n)}>
                      {n} ₴
                    </button>
                  ))}
                </div>
                <label className="field">
                  <span className="muted">Отримано від клієнта</span>
                  <input
                    type="number"
                    autoFocus
                    className="money"
                    value={payCashInput}
                    onChange={(e) => setPayCashInput(Number(e.target.value))}
                    data-testid="pos-pay-received"
                  />
                </label>
                <div className="pos-change money">
                  Решта:{' '}
                  <strong data-testid="pos-change">
                    {Math.max(0, Math.round((payCashInput - total) * 100) / 100).toFixed(2)} ₴
                  </strong>
                </div>
              </>
            )}
            {payDrawer === 'mixed' && (
              <>
                <label className="field">
                  <span className="muted">Готівка</span>
                  <input
                    type="number"
                    className="money"
                    value={paidCash}
                    onChange={(e) => {
                      const c = Number(e.target.value)
                      setPaidCash(c)
                      setPaidCard(Math.max(0, Math.round((total - c) * 100) / 100))
                    }}
                  />
                </label>
                <label className="field">
                  <span className="muted">Картка</span>
                  <input
                    type="number"
                    className="money"
                    value={paidCard}
                    onChange={(e) => {
                      const c = Number(e.target.value)
                      setPaidCard(c)
                      setPaidCash(Math.max(0, Math.round((total - c) * 100) / 100))
                    }}
                  />
                </label>
              </>
            )}
            {payDrawer === 'card' && (
              <p className="muted">Списується повна сума {total.toFixed(2)} ₴ з картки (без терміналу agent).</p>
            )}
            {overstockLines().length > 0 && (
              <div className="error-box" data-testid="pos-overstock-warn" role="alert" style={{ marginTop: 8 }}>
                <strong>Понад залишок:</strong>{' '}
                {overstockLines()
                  .slice(0, 3)
                  .map((o) => `${o.name} (${o.qty}/${o.available})`)
                  .join('; ')}
                {overstockLines().length > 3 ? '…' : ''}
              </div>
            )}
            <div className="toolbar" style={{ marginTop: '1rem' }}>
              <button className="btn btn-ghost" type="button" onClick={() => setPayDrawer(null)}>
                Скасувати
              </button>
              <button
                className="btn btn-success btn-lg"
                type="button"
                disabled={busy}
                onClick={() => void confirmPayDrawer()}
                data-testid="pos-pay-confirm"
              >
                {busy ? 'Оплата…' : overstockLines().length ? 'Оплатити (надлишок)' : 'Оплатити'}
              </button>
            </div>
          </div>
        </div>
      )}

      {showSearch && (
        <div
          className="pos-modal pos-search-modal"
          role="dialog"
          aria-modal="true"
          aria-labelledby="pos-search-title"
          onClick={() => setShowSearch(false)}
        >
          <div className="pos-modal-card pos-search-card" ref={searchModalRef} onClick={(e) => e.stopPropagation()}>
            <h3 id="pos-search-title" style={{ marginTop: 0 }}>Пошук товару (F2)</h3>
            <div className="toolbar">
              <input
                autoFocus
                aria-label="Пошук товару"
                value={searchQ}
                onChange={(e) => setSearchQ(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && (e.preventDefault(), searchProducts())}
                placeholder="Назва / артикул / штрихкод"
              />
              <button className="btn btn-primary" type="button" onClick={searchProducts}>
                Знайти
              </button>
            </div>
            <div className="pos-search-hits">
              {searchHits.map((p) => (
                <button
                  key={p.id}
                  type="button"
                  className="btn btn-ghost pos-search-hit"
                  onClick={() => {
                    addProduct(p)
                    addQuick(p)
                    setShowSearch(false)
                    scanRef.current?.focus()
                  }}
                >
                  <span>
                    <strong>{p.name}</strong>
                    <div className="muted" style={{ fontSize: '0.8rem' }}>
                      {p.article || p.barcode || '—'} · +quick
                    </div>
                  </span>
                  <span className="money">{p.retailPrice.toFixed(2)}</span>
                </button>
              ))}
              {searchQ && searchHits.length === 0 && (
                <EmptyState title="Нічого не знайдено" description="Спробуйте інший запит" />
              )}
            </div>
          </div>
        </div>
      )}

      <PrintPreviewModal
        open={showPrintPreview}
        onClose={() => setShowPrintPreview(false)}
        title="Перегляд чека"
        receipt={{
          shopName: brandName,
          number: lastSaleId ? lastSaleId.slice(0, 8) : undefined,
          lines:
            lastReceipt?.lines ||
            cart.map((l) => ({
              name: l.name,
              qty: l.quantity,
              sum: l.price * l.quantity * (1 - l.discountPercent / 100),
            })),
          total: lastReceipt?.total ?? total,
        }}
        onPrint={async () => {
          if (lastSaleId) await printReceipt(lastSaleId)
          setShowPrintPreview(false)
        }}
      />
    </div>
  )
}
