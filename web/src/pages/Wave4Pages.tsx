import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api, type Product, type Warehouse, type Doc, DocumentType, money } from '../api/client'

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

/** Command palette overlay */
export function CommandPalette({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [q, setQ] = useState('')
  const [hits, setHits] = useState<any[]>([])

  useEffect(() => {
    if (!open) return
    const t = setTimeout(() => {
      if (q.trim().length < 1) { setHits([]); return }
      api<any[]>(`/api/search?q=${encodeURIComponent(q)}`).then(setHits).catch(() => setHits([]))
    }, 200)
    return () => clearTimeout(t)
  }, [q, open])

  if (!open) return null
  return (
    <div className="pos-modal" onClick={onClose}>
      <div className="pos-modal-card" onClick={(e) => e.stopPropagation()} style={{ width: 'min(560px, 100%)' }}>
        <input
          autoFocus
          placeholder="Пошук товарів, партнерів, документів… (Ctrl+K)"
          value={q}
          onChange={(e) => setQ(e.target.value)}
          style={{ width: '100%', fontSize: '1.1rem', padding: '0.75rem' }}
        />
        <div style={{ maxHeight: 320, overflow: 'auto', marginTop: 8 }}>
          {hits.map((h, i) => (
            <div key={i} style={{ padding: '0.5rem', borderBottom: '1px solid var(--border)' }}>
              <span className="badge badge-ok">{h.type}</span>{' '}
              <strong>{h.title}</strong>
              <div className="muted" style={{ fontSize: '0.85rem' }}>{h.subtitle}</div>
            </div>
          ))}
          {q && hits.length === 0 && <div className="empty">Нічого не знайдено</div>}
        </div>
        <div className="muted" style={{ fontSize: '0.8rem', marginTop: 8 }}>
          Швидкі посилання:{' '}
          <Link to="/pos" onClick={onClose}>Каса</Link> ·{' '}
          <Link to="/receipts" onClick={onClose}>Прихід</Link> ·{' '}
          <Link to="/reports" onClick={onClose}>Звіти</Link>
        </div>
      </div>
    </div>
  )
}
