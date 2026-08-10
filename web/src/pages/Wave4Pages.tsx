import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { api, type Product, type Warehouse, type Doc, DocumentType, money } from '../api/client'
import { trapFocus } from '../lib/focusTrap'
import { track } from '../lib/telemetry'

export function PeriodsPage() {
  const [data, setData] = useState<any>(null)
  const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10))
  const [delDate, setDelDate] = useState(() => new Date(Date.now() - 365 * 864e5).toISOString().slice(0, 10))
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')

  async function load() {
    setData(await api('/api/periods'))
  }
  useEffect(() => { load().catch((e) => setErr(e.message)) }, [])

  return (
    <div>
      <h1 className="page-title">Закриття періодів</h1>
      <p className="page-sub">Після закриття документи в минулих періодах не змінюються. Видалення статистик — лише в закритому.</p>
      {err && <div className="error-box">{err}</div>}
      {msg && <div className="card" style={{ marginBottom: 8, borderColor: 'rgba(34,197,94,0.4)' }}>{msg}</div>}
      <p>Останнє закриття: <strong>{data?.lastClosedTo ? new Date(data.lastClosedTo).toLocaleDateString('uk-UA') : 'немає'}</strong></p>
      <div className="toolbar">
        <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
        <button className="btn btn-primary" type="button" onClick={async () => {
          try {
            const r = await api<any>('/api/periods/close', { method: 'POST', body: JSON.stringify({ periodTo: date, comment: 'Закриття з UI' }) })
            setMsg(`Закрито до ${new Date(r.periodTo).toLocaleDateString('uk-UA')}, docs=${r.documentsCount}`)
            await load()
          } catch (e) { setErr((e as Error).message) }
        }}>Закрити період</button>
      </div>
      <div className="toolbar" style={{ marginTop: 16 }}>
        <input type="date" value={delDate} onChange={(e) => setDelDate(e.target.value)} />
        <button className="btn btn-danger" type="button" onClick={async () => {
          if (!confirm('Видалити документи/рухи до цієї дати? Залишки складу збережуться.')) return
          try {
            const r = await api<any>('/api/periods/delete-stats', { method: 'POST', body: JSON.stringify({ before: delDate, keepBalances: true }) })
            setMsg(`Видалено docs=${r.deletedDocuments}, movements=${r.deletedMovements}`)
          } catch (e) { setErr((e as Error).message) }
        }}>Видалити статистику до дати</button>
      </div>
      <div className="card" style={{ padding: 0, marginTop: 16 }}>
        <table>
          <thead><tr><th>З</th><th>По</th><th>Документів</th><th>Коли</th></tr></thead>
          <tbody>{(data?.items || []).map((p: any) => (
            <tr key={p.id}>
              <td>{new Date(p.periodFrom).toLocaleDateString('uk-UA')}</td>
              <td>{new Date(p.periodTo).toLocaleDateString('uk-UA')}</td>
              <td>{p.documentsCount}</td>
              <td>{new Date(p.closedAt).toLocaleString('uk-UA')}</td>
            </tr>
          ))}</tbody>
        </table>
      </div>
    </div>
  )
}

export function TemplatesPage() {
  const [items, setItems] = useState<any[]>([])
  const [edit, setEdit] = useState<any>(null)
  const [preview, setPreview] = useState('')
  const [docs, setDocs] = useState<Doc[]>([])
  const [docId, setDocId] = useState('')
  const [msg, setMsg] = useState('')

  async function load() {
    setItems(await api('/api/templates'))
    const d = await api<Doc[]>(`/api/documents?type=${DocumentType.Sale}`)
    setDocs(d)
    if (d[0]) setDocId(d[0].id)
  }
  useEffect(() => { load() }, [])

  return (
    <div>
      <h1 className="page-title">Шаблони друку</h1>
      <p className="page-sub">Плейсхолдери: {"{{company}} {{number}} {{date}} {{lines}} {{total}} {{barcode}} …"}</p>
      {msg && <div className="card" style={{ marginBottom: 8 }}>{msg}</div>}
      <div className="grid-2">
        <div className="card" style={{ padding: 0 }}>
          <table>
            <thead><tr><th>Код</th><th>Назва</th><th>Default</th><th></th></tr></thead>
            <tbody>{items.map((t) => (
              <tr key={t.id}>
                <td><code>{t.code}</code></td>
                <td>{t.name}</td>
                <td>{t.isDefault ? '✓' : ''}</td>
                <td><button className="btn btn-ghost" type="button" onClick={() => setEdit({ ...t })}>Редагувати</button></td>
              </tr>
            ))}</tbody>
          </table>
        </div>
        {edit && (
          <form className="card" onSubmit={async (e) => {
            e.preventDefault()
            await api('/api/templates', { method: 'POST', body: JSON.stringify(edit) })
            setMsg('Збережено')
            setEdit(null)
            await load()
          }}>
            <input value={edit.name} onChange={(e) => setEdit({ ...edit, name: e.target.value })} style={{ width: '100%' }} />
            <textarea value={edit.body} onChange={(e) => setEdit({ ...edit, body: e.target.value })} rows={14} style={{ width: '100%', marginTop: 8, fontFamily: 'monospace' }} />
            <label style={{ display: 'flex', gap: 8, marginTop: 8 }}>
              <input type="checkbox" checked={edit.isDefault} onChange={(e) => setEdit({ ...edit, isDefault: e.target.checked })} />
              За замовчуванням
            </label>
            <button className="btn btn-success" type="submit" style={{ marginTop: 8 }}>Зберегти</button>
          </form>
        )}
      </div>
      <div className="toolbar" style={{ marginTop: 16 }}>
        <select value={docId} onChange={(e) => setDocId(e.target.value)}>
          {docs.map((d) => <option key={d.id} value={d.id}>{d.number}</option>)}
        </select>
        <button className="btn btn-primary" type="button" onClick={async () => {
          if (!docId) return
          const r = await api<{ text: string }>(`/api/templates/preview/receipt/${docId}`, { method: 'POST' })
          setPreview(r.text)
        }}>Превʼю чека</button>
      </div>
      {preview && <pre className="card" style={{ whiteSpace: 'pre-wrap', fontFamily: 'monospace' }}>{preview}</pre>}
    </div>
  )
}

export function StoreOrdersPage() {
  const [docs, setDocs] = useState<Doc[]>([])
  const [wh, setWh] = useState<Warehouse[]>([])
  const [products, setProducts] = useState<Product[]>([])
  const [fromId, setFromId] = useState('')
  const [toId, setToId] = useState('')
  const [productId, setProductId] = useState('')
  const [qty, setQty] = useState(5)
  const [lines, setLines] = useState<{ productId: string; name: string; quantity: number }[]>([])
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')

  async function load() {
    setDocs(await api(`/api/documents?type=${DocumentType.StoreOrder}`))
  }
  useEffect(() => {
    Promise.all([api<Warehouse[]>('/api/warehouse/warehouses'), api<Product[]>('/api/products')]).then(([w, p]) => {
      setWh(w); setProducts(p)
      if (w[0]) setFromId(w[0].id)
      if (w[1]) setToId(w[1].id)
      else if (w[0]) setToId(w[0].id)
      if (p[0]) setProductId(p[0].id)
    })
    load()
  }, [])

  return (
    <div>
      <h1 className="page-title">Замовлення точки на склад</h1>
      <p className="page-sub">Магазин замовляє товар із центрального складу (документ-запит)</p>
      {err && <div className="error-box">{err}</div>}
      {msg && <div className="card" style={{ marginBottom: 8 }}>{msg}</div>}
      <form className="card" onSubmit={async (e) => {
        e.preventDefault()
        try {
          const d = await api<Doc>('/api/documents', {
            method: 'POST',
            body: JSON.stringify({
              type: DocumentType.StoreOrder,
              warehouseId: fromId,
              targetWarehouseId: toId,
              postImmediately: true,
              lines: lines.map((l) => ({ productId: l.productId, quantity: l.quantity, price: 0 })),
            }),
          })
          setMsg(`Замовлення ${d.number}`)
          setLines([])
          await load()
        } catch (ex) { setErr((ex as Error).message) }
      }}>
        <div className="grid-2">
          <label className="field"><span className="muted">Точка (звідки запит / склад магазину)</span>
            <select value={fromId} onChange={(e) => setFromId(e.target.value)}>{wh.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select>
          </label>
          <label className="field"><span className="muted">Центральний склад</span>
            <select value={toId} onChange={(e) => setToId(e.target.value)}>{wh.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select>
          </label>
        </div>
        <div className="toolbar" style={{ marginTop: 8 }}>
          <select value={productId} onChange={(e) => setProductId(e.target.value)} style={{ flex: 2 }}>
            {products.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
          <input type="number" value={qty} onChange={(e) => setQty(Number(e.target.value))} style={{ width: 80 }} />
          <button type="button" className="btn btn-ghost" onClick={() => {
            const p = products.find((x) => x.id === productId)
            if (!p) return
            setLines((prev) => [...prev.filter((l) => l.productId !== p.id), { productId: p.id, name: p.name, quantity: qty }])
          }}>+</button>
        </div>
        <ul>{lines.map((l) => <li key={l.productId}>{l.name} × {l.quantity}</li>)}</ul>
        <button className="btn btn-success" type="submit" disabled={!lines.length}>Створити замовлення</button>
      </form>
      <div className="card" style={{ padding: 0, marginTop: 12 }}>
        <table>
          <thead><tr><th>№</th><th>Дата</th><th>З</th><th>На</th><th>Статус</th></tr></thead>
          <tbody>{docs.map((d) => (
            <tr key={d.id}><td>{d.number}</td><td>{new Date(d.documentDate).toLocaleString('uk-UA')}</td><td>{d.warehouseName}</td><td>{d.targetWarehouseName}</td><td>{d.status === 1 ? 'Проведено' : 'Чернетка'}</td></tr>
          ))}</tbody>
        </table>
      </div>
    </div>
  )
}

export function CompanyPage() {
  const [c, setC] = useState<any>(null)
  const [msg, setMsg] = useState('')
  useEffect(() => { api('/api/company').then(setC) }, [])
  if (!c) return null
  return (
    <div>
      <h1 className="page-title">Реквізити компанії</h1>
      {msg && <div className="card">{msg}</div>}
      <form className="card" onSubmit={async (e) => {
        e.preventDefault()
        await api('/api/company', { method: 'PUT', body: JSON.stringify(c) })
        setMsg('Збережено')
      }}>
        <div className="grid-2">
          <input value={c.name || ''} onChange={(e) => setC({ ...c, name: e.target.value })} placeholder="Назва" />
          <input value={c.legalName || ''} onChange={(e) => setC({ ...c, legalName: e.target.value })} placeholder="Юридична назва" />
          <input value={c.taxId || ''} onChange={(e) => setC({ ...c, taxId: e.target.value })} placeholder="ЄДРПОУ / ІПН" />
          <input value={c.currencyCode || 'UAH'} onChange={(e) => setC({ ...c, currencyCode: e.target.value })} placeholder="Валюта" />
        </div>
        <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>Зберегти</button>
      </form>
    </div>
  )
}

export function ExtendedReportsPage() {
  const [cash, setCash] = useState<any>(null)
  const [turnover, setTurnover] = useState<any[]>([])
  const [suppliers, setSuppliers] = useState<any[]>([])
  const [inv, setInv] = useState<any>(null)

  useEffect(() => {
    Promise.all([
      api('/api/reports/cash'),
      api('/api/reports/turnover'),
      api('/api/reports/suppliers'),
      api('/api/reports/inventory-value'),
    ]).then(([c, t, s, i]) => {
      setCash(c); setTurnover(t as any[]); setSuppliers(s as any[]); setInv(i)
    })
  }, [])

  return (
    <div>
      <h1 className="page-title">Розширені звіти</h1>
      {cash && (
        <div className="grid-2" style={{ marginBottom: 12 }}>
          <div className="card"><div className="muted">Каса (готівка)</div><div style={{ fontSize: '1.5rem', fontWeight: 700 }}>{money(cash.cash)}</div></div>
          <div className="card"><div className="muted">Картка</div><div style={{ fontSize: '1.5rem', fontWeight: 700 }}>{money(cash.card)}</div></div>
          <div className="card"><div className="muted">Чеків</div><div style={{ fontSize: '1.5rem', fontWeight: 700 }}>{cash.checks}</div></div>
          <div className="card"><div className="muted">Склад (собів.)</div><div style={{ fontSize: '1.5rem', fontWeight: 700 }}>{money(inv?.totalCost || 0)}</div></div>
        </div>
      )}
      <div className="card" style={{ padding: 0, marginBottom: 12 }}>
        <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>Обіг товарів</h3>
        <table>
          <thead><tr><th>Товар</th><th>Прихід</th><th>Витрата</th><th>Net</th></tr></thead>
          <tbody>{turnover.slice(0, 30).map((r) => (
            <tr key={r.productId}><td>{r.name}</td><td>{r.inQty}</td><td>{r.outQty}</td><td>{r.net}</td></tr>
          ))}</tbody>
        </table>
      </div>
      <div className="card" style={{ padding: 0 }}>
        <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>Закупівлі по постачальниках</h3>
        <table>
          <thead><tr><th>Постачальник</th><th>Накладних</th><th>Сума</th></tr></thead>
          <tbody>{suppliers.map((s) => (
            <tr key={s.partnerId}><td>{s.name}</td><td>{s.docs}</td><td>{money(s.sum)}</td></tr>
          ))}</tbody>
        </table>
      </div>
    </div>
  )
}

/** Command palette overlay — wave 41 expanded actions */
const PALETTE_ACTIONS: { id: string; label: string; to: string; keywords?: string }[] = [
  { id: 'pos', label: 'Відкрити касу', to: '/pos', keywords: 'pos каса продаж' },
  { id: 'pos-close', label: 'Закрити зміну (Z)', to: '/pos?close=1', keywords: 'z shift close зміна' },
  { id: 'pos-return', label: 'Каса · повернення', to: '/pos?mode=return', keywords: 'return повернення чек' },
  { id: 'receipt', label: 'Новий прихід', to: '/receipts', keywords: 'прихід надходження' },
  { id: 'transfer', label: 'Переміщення', to: '/transfers', keywords: 'transfer склад' },
  { id: 'products-new', label: 'Товари / каталог', to: '/products', keywords: 'товар sku' },
  { id: 'products-labels', label: 'Етикетки товарів', to: '/products?labels=1', keywords: 'label zpl етикетка' },
  { id: 'partners', label: 'Партнери', to: '/partners', keywords: 'клієнт постачальник' },
  { id: 'warehouse', label: 'Склад / залишки', to: '/warehouse', keywords: 'stock залишок' },
  { id: 'warehouse-low', label: 'Низькі залишки', to: '/warehouse?low=1', keywords: 'low мін' },
  { id: 'warehouse-compare', label: 'Порівняння складів', to: '/warehouse?compare=1', keywords: 'compare multi' },
  { id: 'documents', label: 'Документи', to: '/documents', keywords: 'журнал document' },
  { id: 'documents-drafts', label: 'Чернетки документів', to: '/documents?status=0', keywords: 'draft чернетка' },
  { id: 'inbox', label: 'Сповіщення / Inbox', to: '/inbox', keywords: 'notif alert inbox' },
  { id: 'reports', label: 'Звіти', to: '/reports', keywords: 'звіт abc' },
  { id: 'inventory', label: 'Інвентаризація', to: '/inventory', keywords: 'інвент' },
  { id: 'mobile-inv', label: 'Моб. інвентаризація', to: '/mobile/inventory', keywords: 'pwa scan' },
  { id: 'audit', label: 'Аудит', to: '/audit', keywords: 'audit лог' },
  { id: 'settings', label: 'Налаштування', to: '/settings', keywords: 'system' },
  { id: 'backup', label: 'Бекап (налаштування)', to: '/settings', keywords: 'backup бекап' },
  { id: 'writeoff', label: 'Списання', to: '/writeoffs', keywords: 'writeoff' },
  { id: 'invoice', label: 'Рахунки', to: '/invoices', keywords: 'invoice гурт' },
  { id: 'supplier-orders', label: 'Замовлення постачальнику', to: '/supplier-orders', keywords: 'supplier order' },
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
  const [q, setQ] = useState('')
  const [hits, setHits] = useState<any[]>([])
  const [hi, setHi] = useState(0)
  const [recent, setRecent] = useState(loadRecent)
  const cardRef = useRef<HTMLDivElement>(null)

  const actionHits = !q.trim()
    ? PALETTE_ACTIONS.slice(0, 8)
    : PALETTE_ACTIONS.filter((a) =>
        `${a.label} ${a.keywords || ''} ${a.to}`.toLowerCase().includes(q.trim().toLowerCase()),
      ).slice(0, 8)

  useEffect(() => {
    if (!open) return
    setQ('')
    setHi(0)
    setRecent(loadRecent())
    track('nav.command_palette')
  }, [open])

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
      // Wave 49: rich search with stock on products; fallback legacy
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
      // Wave 41: deep-link by entity id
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
    window.location.href = item.to
    onClose()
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
              )})}
            </>
          )}
          {hits.length > 0 && (
            <>
              <div className="muted" style={{ fontSize: '0.75rem', padding: '0.5rem 0.5rem 0.25rem' }}>
                ПОШУК
              </div>
              {hits.map((h, i) => (
                <div key={i} style={{ padding: '0.5rem', borderBottom: '1px solid var(--border)' }}>
                  <span className="badge badge-ok">{h.type}</span>{' '}
                  <strong>{h.title}</strong>
                  <div className="muted" style={{ fontSize: '0.85rem' }}>
                    {h.subtitle}
                  </div>
                </div>
              ))}
            </>
          )}
          {q && hits.length === 0 && actionHits.length === 0 && (
            <div className="empty">Нічого не знайдено</div>
          )}
        </div>
        <div className="muted" style={{ fontSize: '0.8rem', marginTop: 8 }}>
          ↑↓ вибір · Enter · Esc
        </div>
      </div>
    </div>
  )
}
