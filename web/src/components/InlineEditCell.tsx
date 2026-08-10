import { useEffect, useRef, useState, type KeyboardEvent } from 'react'
import './InlineEditCell.css'

type Common = {
  disabled?: boolean
  className?: string
  title?: string
}

type TextProps = Common & {
  kind?: 'text'
  value: string
  display?: string
  placeholder?: string
  onSave: (next: string) => Promise<void> | void
}

type NumberProps = Common & {
  kind: 'number'
  value: number
  display?: string
  step?: string
  min?: number
  onSave: (next: number) => Promise<void> | void
}

type SelectProps = Common & {
  kind: 'select'
  value: string
  display?: string
  options: { value: string; label: string }[]
  onSave: (next: string) => Promise<void> | void
}

type Props = TextProps | NumberProps | SelectProps

export function InlineEditCell(props: Props) {
  const [editing, setEditing] = useState(false)
  const [draft, setDraft] = useState('')
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState('')
  const inputRef = useRef<HTMLInputElement | HTMLSelectElement | null>(null)

  const display =
    props.display ??
    (props.kind === 'number'
      ? Number(props.value).toFixed(2)
      : props.kind === 'select'
        ? props.options.find((o) => o.value === props.value)?.label || '—'
        : props.value || '—')

  useEffect(() => {
    if (editing) inputRef.current?.focus()
  }, [editing])

  function start() {
    if (props.disabled || busy) return
    setErr('')
    if (props.kind === 'number') setDraft(String(props.value ?? 0))
    else setDraft(props.value ?? '')
    setEditing(true)
  }

  async function commit() {
    if (busy) return
    setBusy(true)
    setErr('')
    try {
      if (props.kind === 'number') {
        const n = Number(draft)
        if (Number.isNaN(n)) throw new Error('Некоректне число')
        if (props.min != null && n < props.min) throw new Error(`Мін. ${props.min}`)
        if (n !== props.value) await props.onSave(n)
      } else if (props.kind === 'select') {
        if (draft !== props.value) await props.onSave(draft)
      } else {
        if (draft !== props.value) await props.onSave(draft)
      }
      setEditing(false)
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    } finally {
      setBusy(false)
    }
  }

  function cancel() {
    setEditing(false)
    setErr('')
  }

  function onKey(e: KeyboardEvent) {
    if (e.key === 'Enter') {
      e.preventDefault()
      void commit()
    }
    if (e.key === 'Escape') {
      e.preventDefault()
      cancel()
    }
  }

  if (!editing) {
    return (
      <button
        type="button"
        className={`inline-cell ${props.className || ''}${props.disabled ? ' disabled' : ''}`}
        onClick={start}
        onDoubleClick={start}
        title={props.title || (props.disabled ? undefined : 'Клік для редагування')}
        disabled={props.disabled}
      >
        {display || <span className="muted">—</span>}
      </button>
    )
  }

  return (
    <div className={`inline-edit ${props.className || ''}`}>
      {props.kind === 'select' ? (
        <select
          ref={inputRef as React.RefObject<HTMLSelectElement>}
          value={draft}
          disabled={busy}
          onChange={(e) => setDraft(e.target.value)}
          onBlur={() => void commit()}
          onKeyDown={onKey}
        >
          {props.options.map((o) => (
            <option key={o.value || '_'} value={o.value}>
              {o.label}
            </option>
          ))}
        </select>
      ) : (
        <input
          ref={inputRef as React.RefObject<HTMLInputElement>}
          type={props.kind === 'number' ? 'number' : 'text'}
          step={props.kind === 'number' ? props.step || '0.01' : undefined}
          min={props.kind === 'number' ? props.min : undefined}
          value={draft}
          disabled={busy}
          placeholder={props.kind === 'text' ? props.placeholder : undefined}
          onChange={(e) => setDraft(e.target.value)}
          onBlur={() => void commit()}
          onKeyDown={onKey}
        />
      )}
      {err && <div className="inline-err">{err}</div>}
    </div>
  )
}
