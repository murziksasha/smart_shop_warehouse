import { useEffect, useId, useMemo, useRef, useState } from 'react'
import { IconSearch, IconX } from './Icons'
import './Combobox.css'

export type ComboboxOption = {
  value: string
  label: string
  subtitle?: string
  keywords?: string
}

type Props = {
  options: ComboboxOption[]
  value: string
  onChange: (value: string) => void
  placeholder?: string
  emptyText?: string
  disabled?: boolean
  testId?: string
  allowClear?: boolean
  /** Async filter: when set, parent may update options based on query */
  onQueryChange?: (q: string) => void
  className?: string
  'aria-label'?: string
}

export function Combobox({
  options,
  value,
  onChange,
  placeholder = 'Пошук…',
  emptyText = 'Нічого не знайдено',
  disabled,
  testId,
  allowClear = true,
  onQueryChange,
  className,
  'aria-label': ariaLabel,
}: Props) {
  const listId = useId()
  const rootRef = useRef<HTMLDivElement>(null)
  const inputRef = useRef<HTMLInputElement>(null)
  const [open, setOpen] = useState(false)
  const [q, setQ] = useState('')
  const [hi, setHi] = useState(0)

  const selected = options.find((o) => o.value === value)

  const filtered = useMemo(() => {
    const s = q.trim().toLowerCase()
    if (!s) return options.slice(0, 80)
    return options
      .filter((o) => {
        const hay = `${o.label} ${o.subtitle || ''} ${o.keywords || ''}`.toLowerCase()
        return hay.includes(s)
      })
      .slice(0, 80)
  }, [options, q])

  useEffect(() => {
    if (!open) return
    const onDoc = (e: MouseEvent) => {
      if (!rootRef.current?.contains(e.target as Node)) setOpen(false)
    }
    document.addEventListener('mousedown', onDoc)
    return () => document.removeEventListener('mousedown', onDoc)
  }, [open])

  useEffect(() => {
    setHi(0)
  }, [q, open])

  function pick(v: string) {
    onChange(v)
    setOpen(false)
    setQ('')
    inputRef.current?.blur()
  }

  function onKeyDown(e: React.KeyboardEvent) {
    if (e.key === 'ArrowDown') {
      e.preventDefault()
      setOpen(true)
      setHi((i) => Math.min(i + 1, Math.max(0, filtered.length - 1)))
    } else if (e.key === 'ArrowUp') {
      e.preventDefault()
      setHi((i) => Math.max(i - 1, 0))
    } else if (e.key === 'Enter') {
      e.preventDefault()
      if (open && filtered[hi]) pick(filtered[hi].value)
      else setOpen(true)
    } else if (e.key === 'Escape') {
      e.preventDefault()
      setOpen(false)
      setQ('')
    }
  }

  return (
    <div
      className={`combobox${className ? ` ${className}` : ''}${disabled ? ' disabled' : ''}`}
      ref={rootRef}
      data-testid={testId}
    >
      <div className="combobox-control">
        <span className="combobox-icon" aria-hidden>
          <IconSearch size={16} />
        </span>
        <input
          ref={inputRef}
          type="search"
          className="combobox-input"
          disabled={disabled}
          placeholder={selected && !open && !q ? selected.label : placeholder}
          value={open || q ? q : selected ? selected.label : ''}
          onChange={(e) => {
            setQ(e.target.value)
            setOpen(true)
            onQueryChange?.(e.target.value)
          }}
          onFocus={() => {
            setOpen(true)
            setQ('')
          }}
          onKeyDown={onKeyDown}
          role="combobox"
          aria-expanded={open}
          aria-controls={listId}
          aria-autocomplete="list"
          aria-label={ariaLabel || placeholder}
          autoComplete="off"
        />
        {allowClear && value && !disabled && (
          <button
            type="button"
            className="combobox-clear"
            aria-label="Очистити"
            onClick={() => {
              onChange('')
              setQ('')
              inputRef.current?.focus()
            }}
          >
            <IconX size={14} />
          </button>
        )}
      </div>
      {open && !disabled && (
        <ul className="combobox-list" id={listId} role="listbox">
          {filtered.length === 0 && <li className="combobox-empty muted">{emptyText}</li>}
          {filtered.map((o, i) => (
            <li key={o.value} role="option" aria-selected={o.value === value}>
              <button
                type="button"
                className={`combobox-option${i === hi ? ' hi' : ''}${o.value === value ? ' selected' : ''}`}
                onMouseEnter={() => setHi(i)}
                onClick={() => pick(o.value)}
              >
                <span className="combobox-option-label">{o.label}</span>
                {o.subtitle && <span className="combobox-option-sub muted">{o.subtitle}</span>}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
