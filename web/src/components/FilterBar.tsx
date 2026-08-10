import type { ReactNode } from 'react'
import './FilterBar.css'

export type FilterChip = {
  id: string
  label: string
  active?: boolean
  onClick?: () => void
}

type Props = {
  search?: {
    value: string
    onChange: (v: string) => void
    placeholder?: string
    testId?: string
  }
  chips?: FilterChip[]
  onClear?: () => void
  clearLabel?: string
  extra?: ReactNode
  children?: ReactNode
}

export function FilterBar({ search, chips, onClear, clearLabel = 'Скинути', extra, children }: Props) {
  const hasActive = chips?.some((c) => c.active) || (search?.value && search.value.length > 0)
  return (
    <div className="filter-bar toolbar" data-testid="filter-bar">
      {search && (
        <input
          type="search"
          value={search.value}
          onChange={(e) => search.onChange(e.target.value)}
          placeholder={search.placeholder || 'Пошук…'}
          data-testid={search.testId || 'filter-search'}
          aria-label={search.placeholder || 'Пошук'}
        />
      )}
      {chips && chips.length > 0 && (
        <div className="filter-chips">
          {chips.map((c) => (
            <button
              key={c.id}
              type="button"
              className={`chip${c.active ? ' active' : ''}`}
              onClick={c.onClick}
            >
              {c.label}
            </button>
          ))}
        </div>
      )}
      {children}
      {extra}
      {onClear && hasActive && (
        <button type="button" className="chip-clear" onClick={onClear}>
          {clearLabel}
        </button>
      )}
    </div>
  )
}
