const TOKEN_KEY = 'sft_token'

export function getToken() {
  return localStorage.getItem(TOKEN_KEY)
}

export function setToken(token: string | null) {
  if (token) localStorage.setItem(TOKEN_KEY, token)
  else localStorage.removeItem(TOKEN_KEY)
}

export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers)
  if (!headers.has('Content-Type') && init.body && !(init.body instanceof FormData)) {
    headers.set('Content-Type', 'application/json')
  }
  const token = getToken()
  if (token) headers.set('Authorization', `Bearer ${token}`)

  const res = await fetch(path, { ...init, headers })
  if (res.status === 401) {
    setToken(null)
    if (!path.includes('/auth/login')) {
      window.location.href = '/login'
    }
  }

  if (!res.ok) {
    let message = res.statusText
    try {
      const data = await res.json()
      message = data.message || data.title || message
    } catch {
      /* ignore */
    }
    throw new ApiError(res.status, message)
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
