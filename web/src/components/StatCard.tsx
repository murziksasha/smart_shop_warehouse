import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import './StatCard.css'

type Props = {
  label: string
  value: ReactNode
  hint?: ReactNode
  to?: string
  tone?: 'default' | 'warning' | 'success' | 'danger'
  sparkline?: ReactNode
  testId?: string
}

export function StatCard({ label, value, hint, to, tone = 'default', sparkline, testId }: Props) {
  const className = `stat-card card tone-${tone}${to ? ' clickable' : ''}`
  const body = (
    <>
      <div className="stat-card-label muted">{label}</div>
      <div className="stat-card-value money">{value}</div>
      {(hint || sparkline) && (
        <div className="stat-card-footer">
          {hint && <div className="stat-card-hint muted">{hint}</div>}
          {sparkline}
        </div>
      )}
    </>
  )
  if (to) {
    return (
      <Link to={to} className={className} data-testid={testId || 'stat-card'}>
        {body}
      </Link>
    )
  }
  return (
    <div className={className} data-testid={testId || 'stat-card'}>
      {body}
    </div>
  )
}
