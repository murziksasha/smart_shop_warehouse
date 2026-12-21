import { useLocation } from 'react-router-dom'
import { useEffect, useRef } from 'react'
import { trapFocus } from '../lib/focusTrap'
import './ShortcutsHelp.css'

const GROUPS: { title: string; items: { keys: string; desc: string }[]; paths?: string[] }[] = [
  {
    title: 'Загальні',
    items: [
      { keys: 'Ctrl+K', desc: 'Глобальний пошук / дії' },
      { keys: 'F1', desc: 'Довідка по клавішах (контекстна)' },
      { keys: 'Esc', desc: 'Закрити модалку / меню' },
    ],
  },
  {
    title: 'Товари',
    paths: ['/products'],
    items: [
      { keys: 'Клік', desc: 'Inline-редагування комірки' },
      { keys: 'Enter', desc: 'Зберегти поле' },
      { keys: 'Esc', desc: 'Скасувати редагування' },
    ],
  },
  {
    title: 'Документи',
    paths: ['/receipts', '/transfers', '/writeoffs', '/invoices'],
    items: [
      { keys: 'Enter у скані', desc: 'Додати рядок' },
      { keys: 'Ctrl+Z', desc: 'Скасувати останній рядок' },
    ],
  },
  {
    title: 'Каса (POS)',
    paths: ['/pos'],
    items: [
      { keys: 'F2', desc: 'Пошук товару (+ quick)' },
      { keys: 'F3', desc: 'Клієнт / картка' },
      { keys: 'F4', desc: 'Фокус на сканер' },
      { keys: 'F6', desc: 'Зчитати вагу' },
      { keys: 'F7', desc: 'Оплата терміналом' },
      { keys: 'F8', desc: 'Оплата готівкою (drawer)' },
      { keys: 'F9', desc: 'Відкласти чек' },
      { keys: 'F10', desc: 'Оплата карткою' },
      { keys: 'F12', desc: 'Офлайн-черга' },
      { keys: '+ / −', desc: 'Кількість останнього рядка' },
      { keys: 'Esc', desc: 'Прибрати останній рядок' },
    ],
  },
]

type Props = { open: boolean; onClose: () => void }

export function ShortcutsHelp({ open, onClose }: Props) {
  const location = useLocation()
  const cardRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open || !cardRef.current) return
    return trapFocus(cardRef.current)
  }, [open])

  if (!open) return null

  const path = location.pathname
  const groups = GROUPS.filter((g) => {
    if (!g.paths) return true
    return g.paths.some((p) => path === p || path.startsWith(p + '/'))
  })
  // always show general + at least POS if on pos, else general + matching + POS summary if none
  const shown =
    groups.length > 1
      ? groups
      : [...groups, GROUPS.find((g) => g.title.startsWith('Каса'))!].filter(Boolean)

  return (
    <div
      className="modal-backdrop"
      role="dialog"
      aria-modal="true"
      aria-labelledby="help-title"
      onClick={onClose}
      data-testid="shortcuts-help"
    >
      <div className="modal-card card shortcuts-card" ref={cardRef} onClick={(e) => e.stopPropagation()}>
        <h2 id="help-title" className="page-title" style={{ fontSize: '1.15rem' }}>
          Гарячі клавіші
          <span className="muted" style={{ fontWeight: 400, fontSize: '0.85rem', marginLeft: 8 }}>
            {path}
          </span>
        </h2>
        <div className="shortcuts-grid">
          {shown.map((g) => (
            <div key={g.title}>
              <div className="nav-group-title" style={{ paddingLeft: 0 }}>
                {g.title}
              </div>
              <table className="shortcuts-table">
                <tbody>
                  {g.items.map((it) => (
                    <tr key={it.keys}>
                      <td>
                        <kbd className="kbd">{it.keys}</kbd>
                      </td>
                      <td>{it.desc}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          ))}
        </div>
        <button className="btn btn-primary" type="button" style={{ marginTop: '0.75rem' }} onClick={onClose}>
          Зрозуміло
        </button>
      </div>
    </div>
  )
}
