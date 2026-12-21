import type { ReactNode } from 'react'
import { IconBox } from './Icons'
import './EmptyState.css'

type Props = {
  title: string
  description?: string
  icon?: ReactNode
  action?: ReactNode
  className?: string
}

export function EmptyState({ title, description, icon, action, className }: Props) {
  return (
    <div className={`empty-state${className ? ` ${className}` : ''}`} data-testid="empty-state">
      <div className="empty-state-icon" aria-hidden>
        {icon ?? <IconBox size={36} />}
      </div>
      <div className="empty-state-title">{title}</div>
      {description && <div className="empty-state-desc muted">{description}</div>}
      {action && <div className="empty-state-action">{action}</div>}
    </div>
  )
}
