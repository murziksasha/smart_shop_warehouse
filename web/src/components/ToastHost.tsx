import { useToast } from '../store/toast'
import './ToastHost.css'

export function ToastHost() {
  const { items, dismiss } = useToast()
  if (items.length === 0) return null
  return (
    <div className="toast-host" aria-live="polite" aria-relevant="additions" data-testid="toast-host">
      {items.map((t) => (
        <div key={t.id} className={`toast-item toast-${t.kind}`} role="status">
          <div className="toast-body">
            <strong>{t.title}</strong>
            {t.body && <div className="muted toast-sub">{t.body}</div>}
          </div>
          {t.actionLabel && t.onAction && (
            <button
              type="button"
              className="btn btn-ghost toast-action"
              data-testid="toast-undo"
              onClick={() => {
                t.onAction?.()
                dismiss(t.id)
              }}
            >
              {t.actionLabel}
            </button>
          )}
          <button type="button" className="toast-x" onClick={() => dismiss(t.id)} aria-label="Закрити">
            ×
          </button>
        </div>
      ))}
    </div>
  )
}
