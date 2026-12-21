const TOKEN_KEY = 'sft_token'
const DEFAULT_TIMEOUT_MS = 30_000

export function getToken() {
  return localStorage.getItem(TOKEN_KEY)
}

export function setToken(token: string | null) {
  if (token) localStorage.setItem(TOKEN_KEY, token)
  else localStorage.removeItem(TOKEN_KEY)
}

export class ApiError extends Error {
  status: number
  body?: unknown
  constructor(status: number, message: string, body?: unknown) {
    super(message)
    this.status = status
    this.body = body
  }
}

export type ApiOptions = RequestInit & {
  /** Skip global 401 redirect (e.g. login). */
  skipAuthRedirect?: boolean
  /** Request timeout ms (default 30s). */
  timeoutMs?: number
}

/** Listen for forced logout / session invalidation. */
export type SessionEvent = { type: 'unauthorized' | 'forbidden'; path: string; message: string }

const sessionListeners = new Set<(e: SessionEvent) => void>()

export function onSessionEvent(fn: (e: SessionEvent) => void) {
  sessionListeners.add(fn)
  return () => sessionListeners.delete(fn)
}

function emitSession(e: SessionEvent) {
  sessionListeners.forEach((fn) => {
    try {
      fn(e)
    } catch {
      /* ignore */
    }
  })
}

export async function api<T>(path: string, init: ApiOptions = {}): Promise<T> {
  const { skipAuthRedirect, timeoutMs = DEFAULT_TIMEOUT_MS, ...fetchInit } = init
  const headers = new Headers(fetchInit.headers)
  if (!headers.has('Content-Type') && fetchInit.body && !(fetchInit.body instanceof FormData)) {
    headers.set('Content-Type', 'application/json')
  }
  const token = getToken()
  if (token) headers.set('Authorization', `Bearer ${token}`)

  const ctrl = new AbortController()
  const external = fetchInit.signal
  if (external) {
    if (external.aborted) ctrl.abort()
    else external.addEventListener('abort', () => ctrl.abort(), { once: true })
  }
  const timer = window.setTimeout(() => ctrl.abort(), timeoutMs)

  let res: Response
  try {
    res = await fetch(path, { ...fetchInit, headers, signal: ctrl.signal })
  } catch (err) {
    clearTimeout(timer)
    if (err instanceof DOMException && err.name === 'AbortError') {
      throw new ApiError(0, 'Час очікування запиту вичерпано. Перевірте мережу.')
    }
    throw new ApiError(0, 'Немає звʼязку з сервером. Перевірте, чи запущено API.')
  } finally {
    clearTimeout(timer)
  }

  if (res.status === 401) {
    setToken(null)
    const msg = 'Сесію завершено. Увійдіть знову.'
    emitSession({ type: 'unauthorized', path, message: msg })
    if (!skipAuthRedirect && !path.includes('/auth/login')) {
      const next = encodeURIComponent(window.location.pathname + window.location.search)
      window.location.href = `/login?next=${next}`
    }
  }

  if (!res.ok) {
    let message = res.statusText || `HTTP ${res.status}`
    let body: unknown
    try {
      body = await res.json()
      const data = body as { message?: string; title?: string }
      message = data.message || data.title || message
    } catch {
      /* ignore */
    }
    if (res.status === 403) {
      emitSession({ type: 'forbidden', path, message })
    }
    throw new ApiError(res.status, message, body)
  }

  if (res.status === 204) return undefined as T
  const ct = res.headers.get('content-type') || ''
  if (ct.includes('application/json')) return res.json()
  return undefined as T
}

export async function downloadAuthed(path: string, filename: string) {
  const token = getToken()
  const res = await fetch(path, {
    headers: token ? { Authorization: `Bearer ${token}` } : {},
  })
  if (!res.ok) throw new ApiError(res.status, 'Помилка завантаження')
  const blob = await res.blob()
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename
  a.click()
  URL.revokeObjectURL(url)
}

export type User = {
  id: string
  login: string
  displayName: string
  roleCode: string
  roleName: string
  permissions: string[]
  defaultAccountingCenterId?: string
  mustChangePassword?: boolean
  twoFactorEnabled?: boolean
}

export type Product = {
  id: string
  name: string
  article?: string
  barcode?: string
  unit: string
  purchasePrice: number
  retailPrice: number
  wholesalePrice?: number
  productTypeId?: string
  productTypeName?: string
  isService: boolean
  isActive: boolean
}

export type StockRow = {
  productId: string
  productName: string
  article?: string
  barcode?: string
  unit: string
  quantity: number
  reservedQuantity?: number
  available?: number
  avgPurchasePrice: number
  retailPrice: number
  stockValue: number
  minQty?: number | null
  maxQty?: number | null
  isLowStock?: boolean
}

export type MovementRow = {
  id: string
  occurredAt: string
  productId: string
  productName: string
  barcode?: string
  kind: number
  quantity: number
  unitCost: number
  documentId: string
  documentNumber: string
  documentType: number
}

export type DocumentLine = {
  id: string
  productId: string
  productName: string
  barcode?: string
  quantity: number
  price: number
  purchasePrice: number
  discountPercent: number
  amount: number
  lineNo: number
}

export type Doc = {
  id: string
  type: number
  status: number
  number: string
  documentDate: string
  warehouseId: string
  warehouseName?: string
  targetWarehouseId?: string
  targetWarehouseName?: string
  partnerId?: string
  partnerName?: string
  relatedDocumentId?: string
  relatedDocumentNumber?: string
  totalAmount: number
  discountAmount: number
  paidCash: number
  paidCard: number
  paidBonus?: number
  paidGiftCert?: number
  bonusEarned?: number
  paymentMethod?: number
  invoiceStage?: number
  isWholesale?: boolean
  fiscalStatus?: number
  fiscalFiscalNumber?: string
  comment?: string
  postedAt?: string
  lines: DocumentLine[]
}

export type CashShift = {
  id: string
  accountingCenterId: string
  accountingCenterName: string
  openedByUserId: string
  openedByName: string
  openedAt: string
  closedAt?: string
  openingCash: number
  closingCash: number
  isOpen: boolean
}

export type Warehouse = {
  id: string
  name: string
  isDefault: boolean
  accountingCenterId: string
  accountingCenterName: string
}

export type Partner = {
  id: string
  name: string
  kind: number
  phone?: string
  email?: string
  address?: string
  discountCardCode?: string
  discountPercent: number
  bonusBalance: number
  useWholesale?: boolean
  notes?: string
  isActive: boolean
}

export const DocumentType = {
  Receipt: 1,
  Sale: 2,
  CustomerReturn: 3,
  SupplierReturn: 4,
  WriteOff: 5,
  Inventory: 6,
  Revaluation: 7,
  Transfer: 8,
  Invoice: 9,
  InvoiceShipment: 10,
  StoreOrder: 11,
  Assembly: 12,
  ProductionAct: 13,
  Repair: 14,
  TaxInvoice: 15,
} as const

export const DocumentStatus = {
  Draft: 0,
  Posted: 1,
  Cancelled: 2,
} as const

export const DocTypeLabel: Record<number, string> = {
  1: 'Прихід',
  2: 'Реалізація',
  3: 'Повернення клієнта',
  4: 'Повернення постачальнику',
  5: 'Списання',
  6: 'Інвентаризація',
  7: 'Переоцінка',
  8: 'Переміщення',
  9: 'Рахунок',
  10: 'Відвантаження',
  11: 'Замовлення точки',
  12: 'Комплектація',
  13: 'Виробничий акт',
  14: 'Ремонт',
  15: 'Податкова накладна',
}

export function money(n: number) {
  return new Intl.NumberFormat('uk-UA', { style: 'currency', currency: 'UAH' }).format(n)
}

export function formatDateTime(iso: string | Date | undefined | null) {
  if (!iso) return '—'
  const d = typeof iso === 'string' ? new Date(iso) : iso
  if (Number.isNaN(d.getTime())) return '—'
  return d.toLocaleString('uk-UA')
}

export function formatDate(iso: string | Date | undefined | null) {
  if (!iso) return '—'
  const d = typeof iso === 'string' ? new Date(iso) : iso
  if (Number.isNaN(d.getTime())) return '—'
  return d.toLocaleDateString('uk-UA')
}
