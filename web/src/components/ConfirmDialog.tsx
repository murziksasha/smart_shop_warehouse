import { useEffect, useState } from 'react'
import './ConfirmDialog.css'

type Pending = {
  title: string
  body?: string
  confirmLabel?: string
  danger?: boolean
  resolve: (ok: boolean) => void
}

let setter: ((p: Pending | null) => void) | null = null

/** Imperative confirm (replaces window.confirm with styled modal). */
export function confirmDialog(opts: {
  title: string
  body?: string
  confirmLabel?: string
  danger?: boolean
}): Promise<boolean> {
  return new Promise((resolve) => {
    if (!setter) {
      resolve(window.confirm(opts.title + (opts.body ? `\n${opts.body}` : '')))
      return
    }
    setter({ ...opts, resolve })
  })
}

export function ConfirmDialogHost() {
  const [pending, setPending] = useState<Pending | null>(null)

  useEffect(() => {
    setter = setPending
    return () => {
      setter = null
    }
  }, [])

  useEffect(() => {
    if (!pending) return
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        pending.resolve(false)
        setPending(null)
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [pending])

  if (!pending) return null

  return (
    <div className="modal-backdrop confirm-backdrop" role="dialog" aria-modal="true">
      <div className="modal-card card confirm-card">
        <h2 className="page-title" style={{ fontSize: '1.1rem' }}>
          {pending.title}
        </h2>
        {pending.body && (
          <p className="page-sub" style={{ whiteSpace: 'pre-line' }}>
            {pending.body}
          </p>
        )}
        <div className="toolbar" style={{ marginBottom: 0, justifyContent: 'flex-end' }}>
          <button
            type="button"
            className="btn btn-ghost"
            onClick={() => {
              pending.resolve(false)
              setPending(null)
            }}
          >
            Скасувати
          </button>
          <button
            type="button"
            className={pending.danger ? 'btn btn-danger' : 'btn btn-primary'}
            autoFocus
            onClick={() => {
              pending.resolve(true)
              setPending(null)
            }}
          >
            {pending.confirmLabel || 'Підтвердити'}
          </button>
        </div>
      </div>
    </div>
  )
}
