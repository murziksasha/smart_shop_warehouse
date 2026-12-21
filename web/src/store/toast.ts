import { create } from 'zustand'

export type ToastKind = 'info' | 'success' | 'error' | 'warning'

export type ToastItem = {
  id: string
  kind: ToastKind
  title: string
  body?: string
  ttlMs: number
  /** Wave 26: undo action */
  actionLabel?: string
  onAction?: () => void
}

type ToastState = {
  items: ToastItem[]
  push: (
    kind: ToastKind,
    title: string,
    body?: string,
    ttlMs?: number,
    opts?: { actionLabel?: string; onAction?: () => void },
  ) => void
  success: (title: string, body?: string) => void
  error: (title: string, body?: string) => void
  info: (title: string, body?: string) => void
  warning: (title: string, body?: string) => void
  /** Toast with Undo button (default 5s) */
  undo: (title: string, onUndo: () => void, body?: string, ttlMs?: number) => void
  dismiss: (id: string) => void
  clear: () => void
}

let seq = 0

export const useToast = create<ToastState>((set, get) => ({
  items: [],
  push(kind, title, body, ttlMs = 4200, opts) {
    const id = `t-${Date.now()}-${++seq}`
    set((s) => ({
      items: [
        ...s.items.slice(-4),
        {
          id,
          kind,
          title,
          body,
          ttlMs,
          actionLabel: opts?.actionLabel,
          onAction: opts?.onAction,
        },
      ],
    }))
    if (ttlMs > 0) {
      window.setTimeout(() => get().dismiss(id), ttlMs)
    }
  },
  success(title, body) {
    get().push('success', title, body)
  },
  error(title, body) {
    get().push('error', title, body, 6500)
  },
  info(title, body) {
    get().push('info', title, body)
  },
  warning(title, body) {
    get().push('warning', title, body, 5500)
  },
  undo(title, onUndo, body, ttlMs = 5000) {
    get().push('info', title, body, ttlMs, { actionLabel: 'Скасувати', onAction: onUndo })
  },
  dismiss(id) {
    set((s) => ({ items: s.items.filter((t) => t.id !== id) }))
  },
  clear() {
    set({ items: [] })
  },
}))
