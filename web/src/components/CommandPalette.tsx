import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api } from '../api/client'
import { trapFocus } from '../lib/focusTrap'
import { track } from '../lib/telemetry'
import { useAuth } from '../store/auth'

type PaletteAction = {
  id: string
  label: string
  to: string
  keywords?: string
  perm?: string | string[]
}

const PALETTE_ACTIONS: PaletteAction[] = [
  { id: 'pos', label: 'Відкрити касу', to: '/pos', keywords: 'pos каса продаж', perm: 'pos.use' },
  { id: 'pos-close', label: 'Закрити зміну (Z)', to: '/pos?close=1', keywords: 'z shift close зміна', perm: 'pos.use' },
  { id: 'pos-return', label: 'Каса · повернення', to: '/pos?mode=return', keywords: 'return повернення чек', perm: 'pos.use' },
  { id: 'receipt', label: 'Новий прихід', to: '/receipts', keywords: 'прихід надходження', perm: 'documents.post' },
  { id: 'transfer', label: 'Переміщення', to: '/transfers', keywords: 'transfer склад', perm: 'documents.post' },
  { id: 'products-new', label: 'Товари / каталог', to: '/products', keywords: 'товар sku', perm: 'products.view' },
  { id: 'products-labels', label: 'Етикетки товарів', to: '/products?labels=1', keywords: 'label zpl етикетка', perm: 'products.view' },
  { id: 'partners', label: 'Партнери', to: '/partners', keywords: 'клієнт постачальник', perm: 'partners.view' },
  { id: 'warehouse', label: 'Склад / залишки', to: '/warehouse', keywords: 'stock залишок', perm: 'warehouse.view' },
  { id: 'warehouse-low', label: 'Низькі залишки', to: '/warehouse?low=1', keywords: 'low мін', perm: 'warehouse.view' },
  { id: 'warehouse-compare', label: 'Порівняння складів', to: '/warehouse?compare=1', keywords: 'compare multi', perm: 'warehouse.view' },
  { id: 'documents', label: 'Документи', to: '/documents', keywords: 'журнал document', perm: 'documents.view' },
  { id: 'documents-drafts', label: 'Чернетки документів', to: '/documents?status=0', keywords: 'draft чернетка', perm: 'documents.view' },
  { id: 'inbox', label: 'Сповіщення / Inbox', to: '/inbox', keywords: 'notif alert inbox' },
  { id: 'reports', label: 'Звіти', to: '/reports', keywords: 'звіт abc', perm: 'reports.view' },
  { id: 'inventory', label: 'Інвентаризація', to: '/inventory', keywords: 'інвент', perm: 'documents.post' },
  { id: 'mobile-inv', label: 'Моб. інвентаризація', to: '/mobile/inventory', keywords: 'pwa scan', perm: 'documents.post' },
  { id: 'audit', label: 'Аудит', to: '/audit', keywords: 'audit лог', perm: ['settings.manage', 'users.manage'] },
  { id: 'settings', label: 'Налаштування', to: '/settings', keywords: 'system', perm: ['settings.manage', 'users.manage', 'backup.manage', 'integrations.manage'] },
  { id: 'backup', label: 'Бекап (налаштування)', to: '/settings', keywords: 'backup бекап', perm: 'backup.manage' },
  { id: 'writeoff', label: 'Списання', to: '/writeoffs', keywords: 'writeoff', perm: 'documents.post' },
  { id: 'invoice', label: 'Рахунки', to: '/invoices', keywords: 'invoice гурт', perm: 'documents.post' },
  { id: 'supplier-orders', label: 'Замовлення постачальнику', to: '/supplier-orders', keywords: 'supplier order', perm: 'documents.post' },
]

const RECENT_KEY = 'sft_palette_recent'

function loadRecent(): { id: string; label: string; to: string }[] {
  try {
    return JSON.parse(localStorage.getItem(RECENT_KEY) || '[]') as { id: string; label: string; to: string }[]
  } catch {
    return []
  }
}

function pushRecent(item: { id: string; label: string; to: string }) {
  const prev = loadRecent().filter((x) => x.to !== item.to)
  const next = [item, ...prev].slice(0, 8)
  localStorage.setItem(RECENT_KEY, JSON.stringify(next))
}

export function CommandPalette({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { hasPermission } = useAuth()
  const navigate = useNavigate()
  const [q, setQ] = useState('')
  const [hits, setHits] = useState<any[]>([])
  const [hi, setHi] = useState(0)
  const [recent, setRecent] = useState(loadRecent)
  const cardRef = useRef<HTMLDivElement>(null)

  const allowedActions = useMemo(
    () => PALETTE_ACTIONS.filter((a) => !a.perm || hasPermission(a.perm)),
    [hasPermission],
  )
  const allowedPaths = useMemo(() => new Set(allowedActions.map((a) => a.to.split('?')[0])), [allowedActions])

  const actionHits = !q.trim()
    ? allowedActions.slice(0, 8)
    : allowedActions
        .filter((a) => `${a.label} ${a.keywords || ''} ${a.to}`.toLowerCase().includes(q.trim().toLowerCase()))
        .slice(0, 8)

  useEffect(() => {
    if (!open) return
    setQ('')
    setHi(0)
    setRecent(loadRecent().filter((r) => allowedPaths.has(r.to.split('?')[0])))
    track('nav.command_palette')
  }, [open, allowedPaths])

  useEffect(() => {
    if (!open || !cardRef.current) return
    return trapFocus(cardRef.current)
  }, [open])

  useEffect(() => {
    if (!open) return
    const t = setTimeout(() => {
      if (q.trim().length < 1) {
        setHits([])
        return
      }
      api<any[]>(`/api/search/rich?q=${encodeURIComponent(q)}`)
        .then(setHits)
        .catch(() =>
          api<any[]>(`/api/search?q=${encodeURIComponent(q)}`)
            .then(setHits)
            .catch(() => setHits([])),
        )
    }, 200)
    return () => clearTimeout(t)
  }, [q, open])

  const recentHits =
    !q.trim() && recent.length > 0
      ? recent.map((r) => ({ kind: 'recent' as const, id: r.id, label: r.label, to: r.to }))
      : []

  const flat = [
    ...recentHits,
    ...actionHits.map((a) => ({ kind: 'action' as const, ...a })),
    ...hits.map((h, i) => ({
      kind: 'hit' as const,
      id: `hit-${i}`,
      label: h.title,
      subtitle:
        h.type === 'product' && h.available != null
          ? `${h.subtitle || ''}${h.subtitle ? ' · ' : ''}зал. ${h.available}${h.retailPrice != null ? ` · ${Number(h.retailPrice).toFixed(0)}₴` : ''}`
          : h.subtitle,
      type: h.type,
      to:
        h.type === 'product'
          ? `/products?id=${h.id}`
          : h.type === 'partner'
            ? `/partners?id=${h.id}`
            : h.type === 'document'
              ? `/documents?id=${h.id}`
              : '/',
    })),
  ]

  function goTo(item: { id: string; label: string; to: string }) {
    pushRecent({ id: item.id, label: item.label, to: item.to })
    onClose()
    navigate(item.to)
  }

  if (!open) return null
  return (
    <div className="pos-modal" onClick={onClose} data-testid="command-palette" role="dialog" aria-modal="true">
      <div
        className="pos-modal-card"
        ref={cardRef}
        onClick={(e) => e.stopPropagation()}
        style={{ width: 'min(560px, 100%)' }}
      >
        <input
          autoFocus
          aria-label="Швидкий пошук та команди"
          placeholder="Дії, товари, партнери, документи… (Ctrl+K)"
          value={q}
          onChange={(e) => {
            setQ(e.target.value)
            setHi(0)
          }}
          onKeyDown={(e) => {
            if (e.key === 'ArrowDown') {
              e.preventDefault()
              setHi((i) => Math.min(i + 1, Math.max(0, flat.length - 1)))
            } else if (e.key === 'ArrowUp') {
              e.preventDefault()
              setHi((i) => Math.max(i - 1, 0))
            } else if (e.key === 'Enter' && flat[hi]) {
              e.preventDefault()
              goTo(flat[hi])
            } else if (e.key === 'Escape') {
              onClose()
            }
          }}
          style={{ width: '100%', fontSize: '1.1rem', padding: '0.75rem' }}
          data-testid="command-palette-input"
        />
        <div style={{ maxHeight: 360, overflow: 'auto', marginTop: 8 }}>
          {recentHits.length > 0 && (
            <>
              <div className="muted" style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}>
                НЕЩОДАВНІ
              </div>
              {recentHits.map((r, i) => (
                <button
                  key={r.id}
                  type="button"
                  className="btn btn-ghost"
                  data-testid="palette-recent"
                  onClick={() => goTo(r)}
                  style={{
                    display: 'flex',
                    width: '100%',
                    justifyContent: 'space-between',
                    marginBottom: 2,
                    background: hi === i ? 'var(--bg-hover)' : undefined,
                  }}
                >
                  <span>{r.label}</span>
                  <span className="muted" style={{ fontSize: '0.8rem' }}>
                    {r.to}
                  </span>
                </button>
              ))}
            </>
          )}
          {actionHits.length > 0 && (
            <>
              <div className="muted" style={{ fontSize: '0.75rem', padding: '0.25rem 0.5rem' }}>
                ДІЇ
              </div>
              {actionHits.map((a, i) => {
                const idx = recentHits.length + i
                return (
                  <Link
                    key={a.id}
                    to={a.to}
                    onClick={() => {
                      pushRecent({ id: a.id, label: a.label, to: a.to })
                      onClose()
                    }}
                    className="btn btn-ghost"
                    style={{
                      display: 'flex',
                      width: '100%',
                      justifyContent: 'space-between',
                      marginBottom: 2,
                      background: hi === idx ? 'var(--bg-hover)' : undefined,
                    }}
                  >
                    <span>{a.label}</span>
                    <span className="muted" style={{ fontSize: '0.8rem' }}>
                      {a.to}
                    </span>
                  </Link>
                )
              })}
            </>
          )}
          {hits.length > 0 && (
            <>
              <div className="muted" style={{ fontSize: '0.75rem', padding: '0.5rem 0.5rem 0.25rem' }}>
                ПОШУК
              </div>
              {hits.map((h, i) => (
                <button
                  key={i}
                  type="button"
                  className="btn btn-ghost"
                  onClick={() =>
                    goTo({
                      id: `hit-${i}`,
                      label: h.title,
                      to:
                        h.type === 'product'
                          ? `/products?id=${h.id}`
                          : h.type === 'partner'
                            ? `/partners?id=${h.id}`
                            : h.type === 'document'
                              ? `/documents?id=${h.id}`
                              : '/',
                    })
                  }
                  style={{ display: 'block', width: '100%', textAlign: 'left', padding: '0.5rem', borderBottom: '1px solid var(--border)' }}
                >
                  <span className="badge badge-ok">{h.type}</span> <strong>{h.title}</strong>
                  <div className="muted" style={{ fontSize: '0.85rem' }}>
                    {h.subtitle}
                  </div>
                </button>
              ))}
            </>
          )}
          {q && hits.length === 0 && actionHits.length === 0 && <div className="empty">Нічого не знайдено</div>}
        </div>
        <div className="muted" style={{ fontSize: '0.8rem', marginTop: 8 }}>
          ↑↓ вибір · Enter · Esc
        </div>
      </div>
    </div>
  )
}
