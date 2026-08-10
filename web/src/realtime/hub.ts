import * as signalR from '@microsoft/signalr'
import { getToken } from '../api/client'

export type StockChangedPayload = {
  warehouseId: string
  targetWarehouseId?: string | null
  message: string
  documentNumber?: string | null
  documentType?: number | null
  action?: string | null
  at: string
}

export type ProductChangedPayload = {
  productId: string
  action: string
  at: string
}

export type DocumentEventPayload = {
  action: string
  documentId: string
  number: string
  status: number
  at: string
}

export type ToastPayload = {
  title: string
  body: string
  link?: string | null
  at: string
}

type Handlers = {
  onStockChanged?: (p: StockChangedPayload) => void
  onProductChanged?: (p: ProductChangedPayload) => void
  onDocumentEvent?: (p: DocumentEventPayload) => void
  onToast?: (p: ToastPayload) => void
  onConnection?: (state: 'connecting' | 'connected' | 'disconnected' | 'reconnecting') => void
}

let connection: signalR.HubConnection | null = null
let handlers: Handlers = {}
let startPromise: Promise<void> | null = null

function hubUrl() {
  // Same-origin in production (wwwroot); Vite proxies /hubs in dev
  const base = typeof window !== 'undefined' ? window.location.origin : ''
  return `${base}/hubs/app`
}

export function setRealtimeHandlers(next: Handlers) {
  handlers = { ...handlers, ...next }
}

export function getRealtimeConnection() {
  return connection
}

export async function startRealtime(): Promise<signalR.HubConnection | null> {
  const token = getToken()
  if (!token) return null

  if (connection?.state === signalR.HubConnectionState.Connected) return connection
  if (startPromise) {
    await startPromise
    return connection
  }

  if (connection) {
    try {
      await connection.stop()
    } catch {
      /* ignore */
    }
    connection = null
  }

  connection = new signalR.HubConnectionBuilder()
    .withUrl(hubUrl(), {
      accessTokenFactory: () => getToken() || '',
    })
    .withAutomaticReconnect([0, 1000, 2000, 5000, 10000, 30000])
    .configureLogging(signalR.LogLevel.Warning)
    .build()

  connection.on('stockChanged', (p: StockChangedPayload) => handlers.onStockChanged?.(p))
  connection.on('productChanged', (p: ProductChangedPayload) => handlers.onProductChanged?.(p))
  connection.on('documentEvent', (p: DocumentEventPayload) => handlers.onDocumentEvent?.(p))
  connection.on('toast', (p: ToastPayload) => handlers.onToast?.(p))

  connection.onreconnecting(() => handlers.onConnection?.('reconnecting'))
  connection.onreconnected(() => handlers.onConnection?.('connected'))
  connection.onclose(() => handlers.onConnection?.('disconnected'))

  startPromise = (async () => {
    handlers.onConnection?.('connecting')
    try {
      await connection!.start()
      handlers.onConnection?.('connected')
      try {
        await connection!.invoke('JoinStockBroadcast')
      } catch {
        /* method optional on older servers */
      }
    } catch (err) {
      console.warn('SignalR start failed', err)
      handlers.onConnection?.('disconnected')
    } finally {
      startPromise = null
    }
  })()

  await startPromise
  return connection
}

export async function stopRealtime() {
  if (connection) {
    try {
      await connection.stop()
    } catch {
      /* ignore */
    }
    connection = null
  }
}

export async function joinWarehouse(warehouseId: string) {
  if (!connection || connection.state !== signalR.HubConnectionState.Connected) return
  try {
    await connection.invoke('JoinWarehouse', warehouseId)
  } catch {
    /* ignore */
  }
}

export async function leaveWarehouse(warehouseId: string) {
  if (!connection || connection.state !== signalR.HubConnectionState.Connected) return
  try {
    await connection.invoke('LeaveWarehouse', warehouseId)
  } catch {
    /* ignore */
  }
}
