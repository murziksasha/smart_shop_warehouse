import type { ReactNode } from 'react'
import './ErrorPanel.css'

type Props = {
  title?: string
  message: string
  onRetry?: () => void
  retryLabel?: string
  children?: ReactNode
  className?: string
}

export function ErrorPanel({
  title = 'Помилка',
  message,
  onRetry,
  retryLabel = 'Повторити',
  children,
  className,
}: Props) {
  return (
    <div className={`error-panel${className ? ` ${className}` : ''}`} role="alert" data-testid="error-panel">
      <div className="error-panel-body">
        <strong className="error-panel-title">{title}</strong>
        <div className="error-panel-msg">{message}</div>
        {children}
      </div>
      {onRetry && (
        <button type="button" className="btn btn-ghost" onClick={onRetry} data-testid="error-retry">
          {retryLabel}
        </button>
      )}
    </div>
  )
}
