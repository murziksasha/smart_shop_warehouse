import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import './PageHeader.css'

export type Crumb = { label: string; to?: string }

type Props = {
  title: string
  subtitle?: ReactNode
  breadcrumbs?: Crumb[]
  actions?: ReactNode
  testId?: string
}

export function PageHeader({ title, subtitle, breadcrumbs, actions, testId }: Props) {
  return (
    <header className="page-header" data-testid={testId || 'page-header'}>
      {breadcrumbs && breadcrumbs.length > 0 && (
        <nav className="page-breadcrumbs" aria-label="Шлях">
          {breadcrumbs.map((c, i) => (
            <span key={`${c.label}-${i}`} className="page-crumb">
              {i > 0 && <span className="page-crumb-sep" aria-hidden>/</span>}
              {c.to ? (
                <Link to={c.to}>{c.label}</Link>
              ) : (
                <span className="page-crumb-current">{c.label}</span>
              )}
            </span>
          ))}
        </nav>
      )}
      <div className="page-header-row">
        <div className="page-header-text">
          <h1 className="page-title">{title}</h1>
          {subtitle && <div className="page-sub">{subtitle}</div>}
        </div>
        {actions && <div className="page-header-actions">{actions}</div>}
      </div>
    </header>
  )
}
