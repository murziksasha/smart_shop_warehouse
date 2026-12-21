import { useEffect, useState, type FormEvent } from 'react'
import { api, type Product, type Warehouse, type Partner, type Doc, DocumentType, money } from '../api/client'

/* —— Locations —— */
export function LocationsPage() {
  const [wh, setWh] = useState<Warehouse[]>([])
  const [wid, setWid] = useState('')
  const [locs, setLocs] = useState<any[]>([])
  const [map, setMap] = useState<any[]>([])
  const [code, setCode] = useState('')
  const [products, setProducts] = useState<Product[]>([])
  const [assign, setAssign] = useState({ productId: '', locationId: '', qty: 1 })
  const [err, setErr] = useState('')

  async function load(w = wid) {
    if (!w) return
    setLocs(await api(`/api/locations?warehouseId=${w}`))
    setMap(await api(`/api/locations/map?warehouseId=${w}`))
  }

  useEffect(() => {
    Promise.all([api<Warehouse[]>('/api/warehouse/warehouses'), api<Product[]>('/api/products')]).then(([w, p]) => {
      setWh(w)
      setProducts(p)
      if (w[0]) {
        setWid(w[0].id)
        load(w[0].id)
      }
      if (p[0]) setAssign((a) => ({ ...a, productId: p[0].id }))
    })
  }, [])

  return (
    <div>
      <h1 className="page-title">Місця зберігання</h1>
      <p className="page-sub">Адресне зберігання на складі (стелаж / комірка)</p>
      {err && <div className="error-box">{err}</div>}
      <div className="toolbar">
        <select value={wid} onChange={(e) => { setWid(e.target.value); load(e.target.value) }}>
          {wh.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
        </select>
        <input placeholder="Код A-01" value={code} onChange={(e) => setCode(e.target.value)} />
        <button className="btn btn-primary" type="button" onClick={async () => {
          try {
            await api('/api/locations', { method: 'POST', body: JSON.stringify({ warehouseId: wid, code, name: code }) })
            setCode('')
            await load()
          } catch (e) { setErr((e as Error).message) }
        }}>Додати місце</button>
      </div>
      <div className="grid-2">
        <div className="card">
          <h3 style={{ marginTop: 0 }}>Місця</h3>
          <ul>{locs.map((l) => <li key={l.id}><code>{l.code}</code> {l.name}
            <button className="btn btn-ghost" type="button" style={{ marginLeft: 8 }} onClick={() => setAssign((a) => ({ ...a, locationId: l.id }))}>обрати</button>
          </li>)}</ul>
        </div>
        <div className="card">
          <h3 style={{ marginTop: 0 }}>Привʼязати товар</h3>
          <select value={assign.productId} onChange={(e) => setAssign({ ...assign, productId: e.target.value })} style={{ width: '100%' }}>
            {products.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
          <input type="number" value={assign.qty} onChange={(e) => setAssign({ ...assign, qty: Number(e.target.value) })} style={{ width: '100%', marginTop: 8 }} />
          <button className="btn btn-success" type="button" style={{ marginTop: 8 }} disabled={!assign.locationId} onClick={async () => {
            await api('/api/locations/assign', { method: 'POST', body: JSON.stringify({ warehouseId: wid, productId: assign.productId, storageLocationId: assign.locationId, quantity: assign.qty }) })
            await load()
          }}>Зберегти</button>
          <table style={{ marginTop: 12, width: '100%' }}>
            <thead><tr><th>Товар</th><th>Місце</th><th>К-сть</th></tr></thead>
            <tbody>{map.map((m, i) => <tr key={i}><td>{m.product}</td><td>{m.location}</td><td>{m.quantity}</td></tr>)}</tbody>
          </table>
        </div>
      </div>
    </div>
  )
}

/* —— Serials —— */
export function SerialsPage() {
  const [items, setItems] = useState<any[]>([])
  const [products, setProducts] = useState<Product[]>([])
  const [form, setForm] = useState({ productId: '', serial: '', warrantyMonths: 12 })
  const [err, setErr] = useState('')

  async function load() {
    setItems(await api('/api/serials'))
  }
  useEffect(() => {
    api<Product[]>('/api/products').then((p) => { setProducts(p); if (p[0]) setForm((f) => ({ ...f, productId: p[0].id })) })
    load().catch((e) => setErr(e.message))
  }, [])

  return (
    <div>
      <h1 className="page-title">Серійні номери / гарантія</h1>
      {err && <div className="error-box">{err}</div>}
      <form className="card" style={{ marginBottom: 12 }} onSubmit={async (e) => {
        e.preventDefault()
        try {
          await api('/api/serials', { method: 'POST', body: JSON.stringify(form) })
          setForm((f) => ({ ...f, serial: '' }))
          await load()
        } catch (ex) { setErr((ex as Error).message) }
      }}>
        <div className="grid-2">
          <select value={form.productId} onChange={(e) => setForm({ ...form, productId: e.target.value })}>
            {products.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
          <input required placeholder="S/N" value={form.serial} onChange={(e) => setForm({ ...form, serial: e.target.value })} />
          <input type="number" value={form.warrantyMonths} onChange={(e) => setForm({ ...form, warrantyMonths: Number(e.target.value) })} />
        </div>
        <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>Зареєструвати</button>
      </form>
      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead><tr><th>S/N</th><th>Товар</th><th>Статус</th><th>Гарантія до</th></tr></thead>
          <tbody>{items.map((s) => (
            <tr key={s.id}><td><code>{s.serial}</code></td><td>{s.product?.name}</td><td>{s.status}</td><td>{s.warrantyUntil ? new Date(s.warrantyUntil).toLocaleDateString('uk-UA') : '—'}</td></tr>
          ))}</tbody>
        </table>
      </div>
    </div>
  )
}

/* —— Repairs —— */
export function RepairsPage() {
  const [items, setItems] = useState<any[]>([])
  const [partners, setPartners] = useState<Partner[]>([])
  const [products, setProducts] = useState<Product[]>([])
  const [form, setForm] = useState({ partnerId: '', productId: '', deviceDescription: '', defect: '', warehouseId: '', laborCost: 200 })
  const [err, setErr] = useState('')

  async function load() { setItems(await api('/api/repairs')) }
  useEffect(() => {
    Promise.all([api<Partner[]>('/api/partners?kind=1'), api<Product[]>('/api/products'), api<Warehouse[]>('/api/warehouse/warehouses')])
      .then(([pr, p, w]) => {
        setPartners(pr); setProducts(p)
        setForm((f) => ({ ...f, partnerId: pr[0]?.id || '', productId: p[0]?.id || '', warehouseId: w[0]?.id || '' }))
      })
    load().catch((e) => setErr(e.message))
  }, [])

  return (
    <div>
      <h1 className="page-title">Ремонт і сервіс</h1>
      {err && <div className="error-box">{err}</div>}
      <form className="card" onSubmit={async (e) => {
        e.preventDefault()
        await api('/api/repairs', { method: 'POST', body: JSON.stringify(form) })
        await load()
      }} style={{ marginBottom: 12 }}>
        <div className="grid-2">
          <select value={form.partnerId} onChange={(e) => setForm({ ...form, partnerId: e.target.value })}>
            {partners.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
          <select value={form.productId} onChange={(e) => setForm({ ...form, productId: e.target.value })}>
            {products.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
          <input required placeholder="Пристрій" value={form.deviceDescription} onChange={(e) => setForm({ ...form, deviceDescription: e.target.value })} />
          <input placeholder="Несправність" value={form.defect} onChange={(e) => setForm({ ...form, defect: e.target.value })} />
        </div>
        <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>Прийняти в ремонт</button>
      </form>
      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead><tr><th>№</th><th>Пристрій</th><th>Клієнт</th><th>Статус</th><th>Сума</th><th></th></tr></thead>
          <tbody>{items.map((r) => (
            <tr key={r.id}>
              <td>{r.number}</td><td>{r.deviceDescription}</td><td>{r.partner?.name}</td><td>{r.status}</td><td>{r.totalCost}</td>
              <td>
                <button className="btn btn-ghost" type="button" onClick={async () => { await api(`/api/repairs/${r.id}/status`, { method: 'POST', body: JSON.stringify({ status: 5, workDone: 'Готово', laborCost: 300 }) }); await load() }}>Готово</button>
                <button className="btn btn-ghost" type="button" onClick={async () => { await api(`/api/repairs/${r.id}/status`, { method: 'POST', body: JSON.stringify({ status: 6 }) }); await load() }}>Видати</button>
              </td>
            </tr>
          ))}</tbody>
        </table>
      </div>
    </div>
  )
}

/* —— Production —— */
export function ProductionPage() {
  const [cards, setCards] = useState<any[]>([])
  const [orders, setOrders] = useState<any[]>([])
  const [wh, setWh] = useState<Warehouse[]>([])
  const [wid, setWid] = useState('')
  const [cardId, setCardId] = useState('')
  const [qty, setQty] = useState(1)
  const [err, setErr] = useState('')
  const [ok, setOk] = useState('')

  async function load() {
    setCards(await api('/api/production/tech-cards'))
    setOrders(await api('/api/production/orders'))
  }
  useEffect(() => {
    api<Warehouse[]>('/api/warehouse/warehouses').then((w) => { setWh(w); if (w[0]) setWid(w[0].id) })
    load().then(() => {}).catch((e) => setErr(e.message))
  }, [])
  useEffect(() => { if (cards[0] && !cardId) setCardId(cards[0].id) }, [cards])

  return (
    <div>
      <h1 className="page-title">Виробництво</h1>
      <p className="page-sub">Техкарти, замовлення, акти випуску</p>
      {err && <div className="error-box">{err}</div>}
      {ok && <div className="card" style={{ marginBottom: 8, borderColor: 'rgba(34,197,94,0.4)' }}>{ok}</div>}
      <div className="card" style={{ marginBottom: 12 }}>
        <h3 style={{ marginTop: 0 }}>Техкарти</h3>
        <ul>{cards.map((c) => <li key={c.id}>{c.name} → {c.product?.name} (вихід {c.outputQty})</li>)}</ul>
      </div>
      <form className="card" onSubmit={async (e) => {
        e.preventDefault()
        try {
          const o = await api<any>('/api/production/orders', { method: 'POST', body: JSON.stringify({ techCardId: cardId, warehouseId: wid, plannedQty: qty }) })
          setOk(`Замовлення ${o.number}`)
          await load()
        } catch (ex) { setErr((ex as Error).message) }
      }}>
        <div className="grid-2">
          <select value={cardId} onChange={(e) => setCardId(e.target.value)}>{cards.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select>
          <select value={wid} onChange={(e) => setWid(e.target.value)}>{wh.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select>
          <input type="number" min={1} value={qty} onChange={(e) => setQty(Number(e.target.value))} />
        </div>
        <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>Створити замовлення</button>
      </form>
      <div className="card" style={{ padding: 0, marginTop: 12 }}>
        <table>
          <thead><tr><th>№</th><th>План</th><th>Вироблено</th><th>Собів. мат.</th><th>Статус</th><th></th></tr></thead>
          <tbody>{orders.map((o) => (
            <tr key={o.id}>
              <td>{o.number}</td><td>{o.plannedQty}</td><td>{o.producedQty}</td><td>{o.materialCost?.toFixed?.(2) ?? o.materialCost}</td><td>{o.status}</td>
              <td><button className="btn btn-success" type="button" onClick={async () => {
                try {
                  await api(`/api/production/orders/${o.id}/produce`, { method: 'POST', body: JSON.stringify({ quantity: 1 }) })
                  setOk('Випуск +1')
                  await load()
                } catch (ex) { setErr((ex as Error).message) }
              }}>Випустити 1</button></td>
            </tr>
          ))}</tbody>
        </table>
      </div>
    </div>
  )
}

/* —— Shipping —— */
export function ShippingPage() {
  const [items, setItems] = useState<any[]>([])
  const [form, setForm] = useState({
    carrier: 1,
    recipientName: '',
    recipientPhone: '+380671112233',
    city: 'Київ',
    warehouseRef: '',
    declaredValue: 500,
    weightKg: 1,
  })
  const [track, setTrack] = useState<any>(null)
  const [err, setErr] = useState('')
  const [ok, setOk] = useState('')
  const [cities, setCities] = useState<any[]>([])
  const [warehouses, setWarehouses] = useState<any[]>([])
  const [cityRef, setCityRef] = useState('')

  async function load() {
    setItems(await api('/api/shipments'))
  }
  useEffect(() => {
    load().catch((e) => setErr(e.message))
  }, [])

  async function searchCities() {
    setErr('')
    try {
      const r = await api<any>(`/api/shipments/np/cities?q=${encodeURIComponent(form.city)}`)
      setCities(r.items || [])
      setOk(`Міста: режим ${r.mode}`)
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function searchWh(ref: string) {
    setCityRef(ref)
    setErr('')
    try {
      const r = await api<any>(`/api/shipments/np/warehouses?cityRef=${encodeURIComponent(ref)}`)
      setWarehouses(r.items || [])
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Відправки (НП / Укрпошта)</h1>
      <p className="page-sub">
        Live ТТН Нової Пошти — якщо в Налаштуваннях вимкнено mock і вказано API key (хвиля 17)
      </p>
      {err && <div className="error-box">{err}</div>}
      {ok && <div className="card" style={{ marginBottom: 8 }}>{ok}</div>}
      <form
        className="card"
        onSubmit={async (e) => {
          e.preventDefault()
          setErr('')
          setOk('')
          try {
            const s = await api<any>('/api/shipments', { method: 'POST', body: JSON.stringify(form) })
            setOk(`ТТН ${s.ttn} · ${s.number}`)
            await load()
          } catch (ex) {
            setErr(ex instanceof Error ? ex.message : 'Помилка створення ТТН')
          }
        }}
        style={{ marginBottom: 12 }}
      >
        <div className="grid-2">
          <select value={form.carrier} onChange={(e) => setForm({ ...form, carrier: Number(e.target.value) })}>
            <option value={1}>Нова Пошта</option>
            <option value={2}>Укрпошта</option>
          </select>
          <input
            required
            placeholder="Отримувач (Прізвище Імʼя)"
            value={form.recipientName}
            onChange={(e) => setForm({ ...form, recipientName: e.target.value })}
          />
          <input
            value={form.recipientPhone}
            onChange={(e) => setForm({ ...form, recipientPhone: e.target.value })}
          />
          <div style={{ display: 'flex', gap: 6 }}>
            <input
              style={{ flex: 1 }}
              value={form.city}
              onChange={(e) => setForm({ ...form, city: e.target.value })}
              placeholder="Місто"
            />
            <button className="btn btn-ghost" type="button" onClick={searchCities}>
              Знайти
            </button>
          </div>
          <input
            type="number"
            value={form.declaredValue}
            onChange={(e) => setForm({ ...form, declaredValue: Number(e.target.value) })}
            placeholder="Оголошена вартість"
          />
          <input
            type="number"
            step={0.1}
            value={form.weightKg}
            onChange={(e) => setForm({ ...form, weightKg: Number(e.target.value) })}
            placeholder="Вага кг"
          />
          <input
            value={form.warehouseRef}
            onChange={(e) => setForm({ ...form, warehouseRef: e.target.value })}
            placeholder="Ref відділення (WarehouseRef)"
          />
        </div>
        {cities.length > 0 && (
          <div style={{ marginTop: 8 }}>
            <small>Міста:</small>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6, marginTop: 4 }}>
              {cities.map((c) => (
                <button
                  key={c.refId}
                  type="button"
                  className="btn btn-ghost"
                  onClick={() => {
                    setForm({ ...form, city: c.name || form.city })
                    searchWh(c.refId)
                  }}
                >
                  {c.name}
                </button>
              ))}
            </div>
          </div>
        )}
        {warehouses.length > 0 && (
          <div style={{ marginTop: 8 }}>
            <small>Відділення {cityRef ? `(${cityRef.slice(0, 8)}…)` : ''}:</small>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6, marginTop: 4, maxHeight: 120, overflow: 'auto' }}>
              {warehouses.map((w) => (
                <button
                  key={w.refId}
                  type="button"
                  className="btn btn-ghost"
                  onClick={() => setForm({ ...form, warehouseRef: w.refId })}
                >
                  {w.number ? `№${w.number} ` : ''}
                  {w.description || w.refId}
                </button>
              ))}
            </div>
          </div>
        )}
        <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>
          Створити ТТН
        </button>
      </form>
      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th>№</th>
              <th>ТТН</th>
              <th>Перевізник</th>
              <th>Отримувач</th>
              <th>Статус</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {items.map((s) => (
              <tr key={s.id}>
                <td>{s.number}</td>
                <td>
                  <code>{s.ttn}</code>
                </td>
                <td>{s.carrier === 1 ? 'НП' : s.carrier === 2 ? 'Укрпошта' : s.carrier}</td>
                <td>{s.recipientName}</td>
                <td>{s.status}</td>
                <td>
                  <button
                    className="btn btn-ghost"
                    type="button"
                    onClick={async () => setTrack(await api(`/api/shipments/track/${s.ttn}`))}
                  >
                    Трекінг
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {track && (
        <pre className="card" style={{ marginTop: 12, fontSize: 12 }}>
          {JSON.stringify(track, null, 2)}
        </pre>
      )}
    </div>
  )
}

/* —— Marketplace —— */
export function MarketplacePage() {
  const [conns, setConns] = useState<any[]>([])
  const [orders, setOrders] = useState<any[]>([])
  const [wh, setWh] = useState<Warehouse[]>([])
  const [wid, setWid] = useState('')
  const [statusFilter, setStatusFilter] = useState('all')
  const [selected, setSelected] = useState<Record<string, boolean>>({})
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')

  async function load(status = statusFilter) {
    setConns(await api('/api/marketplace/connections'))
    const q = status && status !== 'all' ? `?status=${encodeURIComponent(status)}` : ''
    setOrders(await api(`/api/marketplace/orders${q}`))
  }
  useEffect(() => {
    api<Warehouse[]>('/api/warehouse/warehouses').then((w) => {
      setWh(w)
      if (w[0]) setWid(w[0].id)
    })
    load().catch((e) => setErr(e.message))
  }, [])

  const openIds = orders.filter((o) => !o.linkedDocumentId && o.status !== 'cancelled').map((o) => o.id)

  return (
    <div>
      <h1 className="page-title">Маркетплейси</h1>
      <p className="page-sub">
        Prom live (Bearer key) або mock · зіставлення SKU/штрихкод · клієнт у CRM · bulk import (хвиля 17)
      </p>
      {err && <div className="error-box">{err}</div>}
      {msg && <div className="card" style={{ marginBottom: 8 }}>{msg}</div>}
      <div className="toolbar">
        {conns.map((c) => (
          <button
            key={c.id}
            className="btn btn-primary"
            type="button"
            onClick={async () => {
              setErr('')
              try {
                const r = await api<any>(`/api/marketplace/connections/${c.id}/sync`, { method: 'POST' })
                setMsg(`${c.name}: ${r.lastSyncStatus || r.mode} (+${r.orders?.length ?? 0})`)
                await load()
              } catch (e) {
                setErr(e instanceof Error ? e.message : 'Sync error')
              }
            }}
          >
            Sync {c.name}
          </button>
        ))}
        <select value={wid} onChange={(e) => setWid(e.target.value)}>
          {wh.map((w) => (
            <option key={w.id} value={w.id}>
              {w.name}
            </option>
          ))}
        </select>
        <select
          value={statusFilter}
          onChange={async (e) => {
            setStatusFilter(e.target.value)
            await load(e.target.value)
          }}
        >
          <option value="all">Усі статуси</option>
          <option value="new">new</option>
          <option value="processing">processing</option>
          <option value="imported">imported</option>
          <option value="cancelled">cancelled</option>
        </select>
        <button
          className="btn btn-ghost"
          type="button"
          onClick={async () => {
            const ids = Object.entries(selected)
              .filter(([, v]) => v)
              .map(([k]) => k)
            const use = ids.length ? ids : openIds
            if (!use.length) {
              setErr('Немає замовлень для імпорту')
              return
            }
            const r = await api<any>('/api/marketplace/orders/bulk-import', {
              method: 'POST',
              body: JSON.stringify({ warehouseId: wid, orderIds: use }),
            })
            setMsg(`Bulk: імпортовано ${r.imported}, помилок ${r.failed}`)
            setSelected({})
            await load()
          }}
        >
          Bulk → облік
        </button>
      </div>
      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th></th>
              <th>External</th>
              <th>Клієнт</th>
              <th>Тел.</th>
              <th>Сума</th>
              <th>Статус</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {orders.map((o) => (
              <tr key={o.id}>
                <td>
                  {!o.linkedDocumentId && (
                    <input
                      type="checkbox"
                      checked={!!selected[o.id]}
                      onChange={(e) => setSelected({ ...selected, [o.id]: e.target.checked })}
                    />
                  )}
                </td>
                <td>
                  <code>{o.externalId}</code>
                </td>
                <td>{o.customerName}</td>
                <td>{o.customerPhone}</td>
                <td>{o.total}</td>
                <td>{o.status}</td>
                <td style={{ display: 'flex', gap: 4 }}>
                  {!o.linkedDocumentId && o.status !== 'cancelled' && (
                    <button
                      className="btn btn-ghost"
                      type="button"
                      onClick={async () => {
                        try {
                          await api(`/api/marketplace/orders/${o.id}/import`, {
                            method: 'POST',
                            body: JSON.stringify({ warehouseId: wid, createPartner: true }),
                          })
                          setMsg('Імпортовано в чернетку продажу (+ клієнт за тел.)')
                          await load()
                        } catch (e) {
                          setErr(e instanceof Error ? e.message : 'Import error')
                        }
                      }}
                    >
                      В облік
                    </button>
                  )}
                  {o.linkedDocumentId && <span className="badge badge-ok">doc</span>}
                  {o.status === 'new' && (
                    <button
                      className="btn btn-ghost"
                      type="button"
                      onClick={async () => {
                        await api(`/api/marketplace/orders/${o.id}/status`, {
                          method: 'PATCH',
                          body: JSON.stringify({ status: 'processing' }),
                        })
                        await load()
                      }}
                    >
                      В роботу
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}

/* —— Messaging —— */
export function MessagingPage() {
  const [campaigns, setCampaigns] = useState<any[]>([])
  const [form, setForm] = useState({ name: 'Акція', channel: 1, body: 'Вітаємо, {name}! Ваші бонуси: {bonus}' })
  const [msg, setMsg] = useState('')

  async function load() { setCampaigns(await api('/api/messaging/campaigns')) }
  useEffect(() => { load() }, [])

  return (
    <div>
      <h1 className="page-title">Розсилки</h1>
      <form className="card" onSubmit={async (e) => {
        e.preventDefault()
        const c = await api<any>('/api/messaging/campaigns', { method: 'POST', body: JSON.stringify(form) })
        setMsg(`Надіслано ${c.sent}, помилок ${c.failed}`)
        await load()
      }}>
        <input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} style={{ width: '100%' }} />
        <select value={form.channel} onChange={(e) => setForm({ ...form, channel: Number(e.target.value) })} style={{ width: '100%', marginTop: 8 }}>
          <option value={1}>SMS</option><option value={2}>Viber</option><option value={3}>Email</option>
        </select>
        <textarea value={form.body} onChange={(e) => setForm({ ...form, body: e.target.value })} rows={3} style={{ width: '100%', marginTop: 8 }} />
        <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>Розіслати</button>
      </form>
      {msg && <p>{msg}</p>}
      <ul>{campaigns.map((c) => <li key={c.id}>{c.name} · {c.channel} · sent {c.sent}/{c.recipients}</li>)}</ul>
    </div>
  )
}

/* —— Bank —— */
export function BankPage() {
  const [items, setItems] = useState<any[]>([])
  const [msg, setMsg] = useState('')

  async function load() { setItems(await api('/api/bank/statements')) }
  useEffect(() => { load() }, [])

  return (
    <div>
      <h1 className="page-title">Банківські виписки</h1>
      <div className="toolbar">
        <button className="btn btn-primary" type="button" onClick={async () => { await api('/api/bank/import', { method: 'POST', body: JSON.stringify({ provider: 1, count: 5 }) }); await load() }}>Імпорт Приват24</button>
        <button className="btn btn-ghost" type="button" onClick={async () => { await api('/api/bank/import', { method: 'POST', body: JSON.stringify({ provider: 2, count: 3 }) }); await load() }}>Імпорт Monobank</button>
        <button className="btn btn-success" type="button" onClick={async () => { const r = await api<any>('/api/bank/match', { method: 'POST' }); setMsg(`Зіставлено: ${r.matched}`); await load() }}>Авто-звірка з рахунками</button>
      </div>
      {msg && <p>{msg}</p>}
      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead><tr><th>Дата</th><th>Сума</th><th>Контрагент</th><th>Провайдер</th><th>Match</th></tr></thead>
          <tbody>{items.map((b) => (
            <tr key={b.id}><td>{new Date(b.operationDate).toLocaleDateString('uk-UA')}</td><td>{b.amount}</td><td>{b.counterpartName}</td><td>{b.provider}</td><td>{b.matched ? '✓' : '—'}</td></tr>
          ))}</tbody>
        </table>
      </div>
    </div>
  )
}

/* —— Payroll —— */
export function PayrollPage() {
  const [periods, setPeriods] = useState<any[]>([])
  const [err, setErr] = useState('')

  async function load() { setPeriods(await api('/api/payroll/periods')) }
  useEffect(() => { load().catch((e) => setErr(e.message)) }, [])

  return (
    <div>
      <h1 className="page-title">Зарплата і мотивація</h1>
      {err && <div className="error-box">{err}</div>}
      <button className="btn btn-primary" type="button" onClick={async () => {
        const to = new Date()
        const from = new Date(); from.setDate(from.getDate() - 30)
        await api('/api/payroll/calculate', { method: 'POST', body: JSON.stringify({ from, to }) })
        await load()
      }}>Розрахувати 30 днів</button>
      {periods.map((p) => (
        <div className="card" key={p.id} style={{ marginTop: 12 }}>
          <strong>{new Date(p.periodFrom).toLocaleDateString('uk-UA')} — {new Date(p.periodTo).toLocaleDateString('uk-UA')}</strong>
          <table style={{ width: '100%', marginTop: 8 }}>
            <thead><tr><th>Співробітник</th><th>Продажі</th><th>Оклад</th><th>Бонус</th><th>Разом</th></tr></thead>
            <tbody>{(p.lines || []).map((l: any) => (
              <tr key={l.id}><td>{l.user?.displayName}</td><td>{l.salesAmount}</td><td>{l.baseSalary}</td><td>{l.bonus}</td><td><strong>{l.total}</strong></td></tr>
            ))}</tbody>
          </table>
        </div>
      ))}
    </div>
  )
}

/* —— Stock limits —— */
export function StockLimitsPage() {
  const [low, setLow] = useState<any[]>([])
  const [limits, setLimits] = useState<any[]>([])
  const [wh, setWh] = useState<Warehouse[]>([])
  const [products, setProducts] = useState<Product[]>([])
  const [suppliers, setSuppliers] = useState<Partner[]>([])
  const [form, setForm] = useState({
    warehouseId: '',
    productId: '',
    minQty: 5,
    maxQty: 50,
    preferredSupplierId: '' as string,
  })
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')

  async function load() {
    setLow(await api(`/api/stock-limits/low?warehouseId=${form.warehouseId || ''}`))
    setLimits(await api(`/api/stock-limits?warehouseId=${form.warehouseId || ''}`))
  }
  useEffect(() => {
    Promise.all([
      api<Warehouse[]>('/api/warehouse/warehouses'),
      api<Product[]>('/api/products'),
      api<Partner[]>('/api/partners?kind=2'),
    ]).then(([w, p, s]) => {
      setWh(w)
      setProducts(p)
      setSuppliers(s)
      setForm((f) => ({
        ...f,
        warehouseId: w[0]?.id || '',
        productId: p[0]?.id || '',
        preferredSupplierId: s[0]?.id || '',
      }))
    })
  }, [])

  useEffect(() => {
    if (form.warehouseId) void load().catch((e) => setErr(e.message))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [form.warehouseId])

  return (
    <div>
      <h1 className="page-title">Мін. залишки / автозамовлення</h1>
      <p className="page-sub">
        Ліміти також редагуються inline на сторінці <a href="/warehouse">Склад</a> (колонки Мін./Макс.)
      </p>
      {err && <div className="error-box">{err}</div>}
      <form
        className="card"
        onSubmit={async (e) => {
          e.preventDefault()
          setMsg('')
          try {
            await api('/api/stock-limits', {
              method: 'PATCH',
              body: JSON.stringify({
                warehouseId: form.warehouseId,
                productId: form.productId,
                minQty: form.minQty,
                maxQty: form.maxQty,
                preferredSupplierId: form.preferredSupplierId || null,
              }),
            })
            setMsg('Ліміт збережено')
            await load()
          } catch (ex) {
            setErr((ex as Error).message)
          }
        }}
      >
        <div className="grid-2">
          <select
            value={form.warehouseId}
            onChange={(e) => setForm({ ...form, warehouseId: e.target.value })}
          >
            {wh.map((w) => (
              <option key={w.id} value={w.id}>
                {w.name}
              </option>
            ))}
          </select>
          <select
            value={form.productId}
            onChange={(e) => setForm({ ...form, productId: e.target.value })}
          >
            {products.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
          <label className="field">
            <span className="muted">Мін.</span>
            <input
              type="number"
              min={0}
              value={form.minQty}
              onChange={(e) => setForm({ ...form, minQty: Number(e.target.value) })}
            />
          </label>
          <label className="field">
            <span className="muted">Макс.</span>
            <input
              type="number"
              min={0}
              value={form.maxQty}
              onChange={(e) => setForm({ ...form, maxQty: Number(e.target.value) })}
            />
          </label>
          <select
            value={form.preferredSupplierId}
            onChange={(e) => setForm({ ...form, preferredSupplierId: e.target.value })}
          >
            <option value="">Постачальник —</option>
            {suppliers.map((s) => (
              <option key={s.id} value={s.id}>
                {s.name}
              </option>
            ))}
          </select>
        </div>
        <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>
          Зберегти ліміт
        </button>
      </form>
      <div className="toolbar" style={{ marginTop: 12 }}>
        <button
          className="btn btn-success"
          type="button"
          onClick={async () => {
            try {
              const d = await api<Doc>('/api/stock-limits/auto-order', {
                method: 'POST',
                body: JSON.stringify({
                  warehouseId: form.warehouseId,
                  supplierId: form.preferredSupplierId,
                }),
              })
              setMsg(`Замовлення ${d.number}`)
            } catch (e) {
              setMsg((e as Error).message)
            }
          }}
        >
          Створити автозамовлення
        </button>
      </div>
      {msg && <p className="muted">{msg}</p>}
      <h3>Нижче мінімуму</h3>
      <ul>
        {low.map((l, i) => (
          <li key={i}>
            {l.product}: {l.qty} (мін {l.minQty}) → замовити {l.suggestedOrder}
          </li>
        ))}
      </ul>
      {!low.length && <p className="muted">Немає позицій нижче мінімуму</p>}
      <h3>Усі ліміти</h3>
      <ul>
        {limits.map((l) => (
          <li key={l.id}>
            {l.product?.name}: {l.minQty}–{l.maxQty}
          </li>
        ))}
      </ul>
    </div>
  )
}

/* —— Tax (+ wave 13 МЕДОК) —— */
export function TaxPage() {
  const [items, setItems] = useState<any[]>([])
  const [docs, setDocs] = useState<Doc[]>([])
  const [docId, setDocId] = useState('')
  const [err, setErr] = useState('')
  const [msg, setMsg] = useState('')
  const [selected, setSelected] = useState<Set<string>>(new Set())

  async function load() {
    setItems(await api('/api/tax/invoices'))
    const d = await api<Doc[]>(`/api/documents?type=${DocumentType.Sale}`)
    setDocs(d.filter((x) => x.status === 1))
    if (d[0]) setDocId(d[0].id)
  }
  useEffect(() => { load().catch((e) => setErr(e.message)) }, [])

  async function exportMedoc(form: 'F1' | 'F2') {
    setErr('')
    setMsg('')
    try {
      const token = localStorage.getItem('sft_token')
      const res = await fetch('/api/tax/medoc-export', {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          ...(token ? { Authorization: `Bearer ${token}` } : {}),
        },
        body: JSON.stringify({
          invoiceIds: selected.size ? [...selected] : null,
          stockForm: form,
        }),
      })
      if (!res.ok) throw new Error(await res.text())
      const blob = await res.blob()
      const a = document.createElement('a')
      const url = URL.createObjectURL(blob)
      a.href = url
      a.download = `medoc-${form}-${Date.now()}.zip`
      a.click()
      URL.revokeObjectURL(url)
      setMsg(`МЕДОК пакет ${form} завантажено`)
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка експорту')
    }
  }

  return (
    <div>
      <h1 className="page-title">Податкові накладні</h1>
      <p className="page-sub">ПН 20% · Ф1/Ф2 · експорт ZIP для МЕДОК (хвиля 13)</p>
      {err && <div className="error-box">{err}</div>}
      {msg && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{msg}</div>}
      <div className="toolbar">
        <select value={docId} onChange={(e) => setDocId(e.target.value)}>
          {docs.map((d) => <option key={d.id} value={d.id}>{d.number} · {money(d.totalAmount)}</option>)}
        </select>
        <button className="btn btn-primary" type="button" onClick={async () => {
          try {
            await api('/api/tax/invoices', { method: 'POST', body: JSON.stringify({ documentId: docId, vatRate: 20 }) })
            await load()
          } catch (e) { setErr((e as Error).message) }
        }}>Створити ПН 20%</button>
        <button className="btn btn-ghost" type="button" onClick={() => exportMedoc('F1')}>МЕДОК ZIP Ф1</button>
        <button className="btn btn-ghost" type="button" onClick={() => exportMedoc('F2')}>МЕДОК ZIP Ф2</button>
      </div>
      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead><tr><th></th><th>№</th><th>Сума без ПДВ</th><th>ПДВ</th><th>Разом</th><th>Ф</th><th>XML</th></tr></thead>
          <tbody>{items.map((t) => (
            <tr key={t.id}>
              <td>
                <input
                  type="checkbox"
                  checked={selected.has(t.id)}
                  onChange={() => {
                    setSelected((prev) => {
                      const n = new Set(prev)
                      if (n.has(t.id)) n.delete(t.id)
                      else n.add(t.id)
                      return n
                    })
                  }}
                />
              </td>
              <td>{t.number}</td>
              <td>{t.amountWithoutVat}</td>
              <td>{t.vatAmount}</td>
              <td>{t.totalWithVat}</td>
              <td>
                <button
                  className="btn btn-ghost"
                  type="button"
                  onClick={async () => {
                    await api(`/api/tax/invoices/${t.id}/stock-form`, {
                      method: 'POST',
                      body: JSON.stringify({ form: t.isFiscalStock ? 'F2' : 'F1' }),
                    })
                    await load()
                  }}
                >
                  {t.isFiscalStock ? 'F1' : 'F2'}
                </button>
              </td>
              <td><code style={{ fontSize: 10 }}>{(t.xmlPayload || '').slice(0, 40)}…</code></td>
            </tr>
          ))}</tbody>
        </table>
      </div>
    </div>
  )
}

/* —— Mobile inventory PWA page (offline-capable) —— */
const INV_CACHE_KEY = 'sft_inv_offline'

export function MobileInventoryPage() {
  const [wh, setWh] = useState<Warehouse[]>([])
  const [wid, setWid] = useState('')
  const [scan, setScan] = useState('')
  const [lines, setLines] = useState<{ productId: string; name: string; book: number; fact: number }[]>([])
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')
  const [online, setOnline] = useState(navigator.onLine)
  const [queueLen, setQueueLen] = useState(() => {
    try {
      return (JSON.parse(localStorage.getItem('sft_inv_queue') || '[]') as unknown[]).length
    } catch {
      return 0
    }
  })

  function refreshQueueLen() {
    try {
      setQueueLen((JSON.parse(localStorage.getItem('sft_inv_queue') || '[]') as unknown[]).length)
    } catch {
      setQueueLen(0)
    }
  }

  useEffect(() => {
    const on = () => {
      setOnline(true)
      // Wave 40: auto-flush offline inventory queue
      void (async () => {
        try {
          const queue = JSON.parse(localStorage.getItem('sft_inv_queue') || '[]') as unknown[]
          if (!queue.length) return
          let ok = 0
          const rest: unknown[] = []
          for (const item of queue) {
            try {
              const res = await api<any>('/api/inventory/offline-sync', {
                method: 'POST',
                body: JSON.stringify(item),
              })
              if (res.status === 'posted' || res.dedup) ok++
              else rest.push(item)
            } catch {
              rest.push(item)
            }
          }
          if (rest.length) localStorage.setItem('sft_inv_queue', JSON.stringify(rest))
          else localStorage.removeItem('sft_inv_queue')
          refreshQueueLen()
          if (ok > 0) setMsg(`Авто-синхрон інвенту: ${ok}`)
        } catch {
          /* ignore */
        }
      })()
    }
    const off = () => setOnline(false)
    window.addEventListener('online', on)
    window.addEventListener('offline', off)
    return () => {
      window.removeEventListener('online', on)
      window.removeEventListener('offline', off)
    }
  }, [])

  const loadWarehouseStock = async (id: string, force = false) => {
    if (!id) return
    try {
      const stock = await api<any[]>(`/api/warehouse/stock?warehouseId=${id}`)
      if (force || !localStorage.getItem(INV_CACHE_KEY)) {
        setLines(stock.map((s) => ({ productId: s.productId, name: s.productName, book: s.quantity, fact: s.quantity })))
      }
    } catch {
      /* offline */
    }
  }

  useEffect(() => {
    const cached = localStorage.getItem(INV_CACHE_KEY)
    let cachedWid = ''
    if (cached) {
      try {
        const data = JSON.parse(cached)
        if (data.lines) setLines(data.lines)
        if (data.wid) {
          cachedWid = data.wid
          setWid(data.wid)
        }
      } catch { /* ignore */ }
    }
    api<Warehouse[]>('/api/warehouse/warehouses').then(async (w) => {
      setWh(w)
      const id = cachedWid || w[0]?.id
      if (id) {
        setWid(id)
        await loadWarehouseStock(id, !cached)
      }
    }).catch(() => setErr('Не вдалося завантажити склади'))
  }, [])

  useEffect(() => {
    localStorage.setItem(INV_CACHE_KEY, JSON.stringify({ wid, lines }))
  }, [wid, lines])

  async function onScan(e: FormEvent) {
    e.preventDefault()
    setErr('')
    try {
      const p = await api<Product>(`/api/products/by-barcode/${encodeURIComponent(scan.trim())}`)
      setLines((prev) => {
        const i = prev.findIndex((x) => x.productId === p.id)
        if (i >= 0) {
          const copy = [...prev]
          copy[i] = { ...copy[i], fact: copy[i].fact + 1 }
          return copy
        }
        return [...prev, { productId: p.id, name: p.name, book: 0, fact: 1 }]
      })
      setScan('')
      setMsg(`+1 ${p.name}`)
      try {
        navigator.vibrate?.(15)
      } catch {
        /* ignore */
      }
    } catch {
      setErr(navigator.onLine ? 'Товар не знайдено' : 'Офлайн: спочатку завантажте каталог online')
    }
  }

  async function postInventory() {
    setErr('')
    const payload = {
      clientKey: `inv-${crypto.randomUUID()}`,
      warehouseId: wid,
      lines: lines.map((l) => ({ productId: l.productId, factQty: l.fact })),
    }
    try {
      if (!navigator.onLine) throw new Error('offline')
      const res = await api<any>('/api/inventory/offline-sync', {
        method: 'POST',
        body: JSON.stringify(payload),
      })
      if (res.status === 'posted') {
        setMsg(`Синхронізовано · документ створено`)
        localStorage.removeItem(INV_CACHE_KEY)
      } else {
        setErr(res.error || res.status)
      }
    } catch {
      // keep in localStorage for later
      const queue = JSON.parse(localStorage.getItem('sft_inv_queue') || '[]')
      queue.push(payload)
      localStorage.setItem('sft_inv_queue', JSON.stringify(queue))
      refreshQueueLen()
      setMsg('Збережено локально (офлайн). Синхронізується при online.')
    }
  }

  async function flushQueue() {
    const queue = JSON.parse(localStorage.getItem('sft_inv_queue') || '[]') as any[]
    if (!queue.length) {
      setMsg('Черга порожня')
      return
    }
    let ok = 0
    const rest: any[] = []
    for (const item of queue) {
      try {
        const res = await api<any>('/api/inventory/offline-sync', { method: 'POST', body: JSON.stringify(item) })
        if (res.status === 'posted' || res.dedup) ok++
        else rest.push(item)
      } catch {
        rest.push(item)
      }
    }
    if (rest.length) localStorage.setItem('sft_inv_queue', JSON.stringify(rest))
    else localStorage.removeItem('sft_inv_queue')
    refreshQueueLen()
    setMsg(`Синхронізовано ${ok}/${queue.length}${rest.length ? ` · лишилось ${rest.length}` : ''}`)
  }

  const diffCount = lines.filter((l) => l.fact !== l.book).length

  return (
    <div className="mobile-inv" data-testid="mobile-inventory" style={{ maxWidth: 520, margin: '0 auto', padding: 12, paddingBottom: 96 }}>
      <div className="page-header" data-testid="page-header">
        <h1 className="page-title">Моб. інвентаризація</h1>
        <p className="page-sub">
          PWA 2.0 · {online ? '● online' : '○ OFFLINE'}
          {queueLen > 0 ? ` · черга ${queueLen}` : ''} · {lines.length} поз.
          {diffCount > 0 ? ` · Δ ${diffCount}` : ''}
        </p>
      </div>
      {!online && (
        <div className="pos-offline-banner" role="status" style={{ marginBottom: 8 }}>
          <strong>Офлайн</strong>
          <span>Рядки в localStorage · синхрон при online</span>
        </div>
      )}
      {err && <div className="error-box" role="alert">{err}</div>}
      {msg && <div className="pos-msg" aria-live="polite">{msg}</div>}
      <select
        aria-label="Склад інвентаризації"
        value={wid}
        onChange={(e) => {
          const nextId = e.target.value
          setWid(nextId)
          void loadWarehouseStock(nextId, true)
        }}
        style={{ width: '100%', marginBottom: 8, minHeight: 44 }}
        data-testid="mobile-inv-warehouse"
      >
        {wh.map((w) => (
          <option key={w.id} value={w.id}>
            {w.name}
          </option>
        ))}
      </select>
      <form onSubmit={onScan} className="pos-scan">
        <input
          value={scan}
          onChange={(e) => setScan(e.target.value)}
          placeholder="Скан штрихкоду…"
          autoFocus
          data-testid="mobile-inv-scan"
          style={{ flex: 1, fontSize: '1.25rem', minHeight: 48, padding: '0.75rem' }}
        />
        <button className="btn btn-primary btn-lg" type="submit" style={{ minHeight: 48 }}>
          +
        </button>
      </form>
      <div className="card" style={{ padding: 0, marginTop: 12, maxHeight: '50vh', overflow: 'auto' }}>
        {lines.length === 0 ? (
          <div className="empty">Відскануйте товар для початку</div>
        ) : (
          <table>
            <thead>
              <tr>
                <th>Товар</th>
                <th className="money">Облік</th>
                <th className="money">Факт</th>
              </tr>
            </thead>
            <tbody>
              {lines.map((l) => (
                <tr key={l.productId} style={l.fact !== l.book ? { background: 'rgba(245,158,11,0.12)' } : undefined}>
                  <td>{l.name}</td>
                  <td className="money">{l.book}</td>
                  <td>
                    <input
                      type="number"
                      className="money"
                      style={{ width: 72, minHeight: 40 }}
                      value={l.fact}
                      onChange={(e) =>
                        setLines((prev) =>
                          prev.map((x) =>
                            x.productId === l.productId ? { ...x, fact: Number(e.target.value) } : x,
                          ),
                        )
                      }
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
      <div style={{ position: 'sticky', bottom: 64, marginTop: 12, display: 'flex', flexDirection: 'column', gap: 8 }}>
        <button
          className="btn btn-success btn-xl"
          type="button"
          style={{ width: '100%' }}
          onClick={postInventory}
          data-testid="mobile-inv-post"
        >
          Провести / зберегти
        </button>
        <button
          className="btn btn-ghost"
          type="button"
          style={{ width: '100%' }}
          data-testid="mobile-inv-flush"
          onClick={() => void flushQueue()}
        >
          Offline-черга {queueLen > 0 ? `(${queueLen})` : ''} · синхрон
        </button>
      </div>
    </div>
  )
}
