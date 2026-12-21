import { useEffect, useState, type FormEvent } from 'react'
import { api, money } from '../api/client'

export function FinancePage() {
  const [tab, setTab] = useState<'cashbook' | 'settlements' | 'distribute'>('cashbook')
  const [centers, setCenters] = useState<any[]>([])
  const [centerId, setCenterId] = useState('')
  const [book, setBook] = useState<any>(null)
  const [settlements, setSettlements] = useState<any[]>([])
  const [partners, setPartners] = useState<any[]>([])
  const [warehouses, setWarehouses] = useState<any[]>([])
  const [err, setErr] = useState('')
  const [msg, setMsg] = useState('')
  const [cashForm, setCashForm] = useState({ kind: 'in', amount: 0, description: '' })
  const [setForm, setSetForm] = useState({ partnerId: '', amount: 0, kind: 'from_customer', comment: '' })
  const [dist, setDist] = useState({ source: '', target: '', productId: '', qty: 1 })

  useEffect(() => {
    Promise.all([
      api<any[]>('/api/warehouse/centers').catch(() => []),
      api<any[]>('/api/partners').catch(() => []),
      api<any[]>('/api/warehouse/warehouses').catch(() => []),
    ]).then(([c, p, w]) => {
      setCenters(c)
      if (c[0]) setCenterId(c[0].id)
      setPartners(p)
      setWarehouses(w)
      if (w[0]) setDist((d) => ({ ...d, source: w[0].id, target: w[1]?.id || w[0].id }))
    })
  }, [])

  async function loadBook() {
    if (!centerId) return
    setBook(await api(`/api/finance/cashbook?centerId=${centerId}`))
  }

  useEffect(() => {
    loadBook().catch((e) => setErr(e.message))
  }, [centerId])

  return (
    <div data-testid="finance-page">
      <div className="page-header" data-testid="page-header">
        <h1 className="page-title">Фінанси / мережа</h1>
        <p className="page-sub">Касова книга · взаєморозрахунки · розподіл</p>
      </div>
      {err && (
        <div className="error-box" role="alert">
          {err}
        </div>
      )}
      {msg && <div className="card" style={{ marginBottom: 12, borderColor: 'rgba(34,197,94,0.4)' }}>{msg}</div>}

      <div className="toolbar">
        {(
          [
            ['cashbook', 'Касова книга'],
            ['settlements', 'Взаєморозрахунки'],
            ['distribute', 'Розподіл'],
          ] as const
        ).map(([k, l]) => (
          <button key={k} type="button" className={`btn ${tab === k ? 'btn-primary' : 'btn-ghost'}`} onClick={() => setTab(k)}>
            {l}
          </button>
        ))}
      </div>

      {tab === 'cashbook' && (
        <div className="grid-2">
          <form
            className="card"
            onSubmit={async (e: FormEvent) => {
              e.preventDefault()
              try {
                await api('/api/finance/cashbook', {
                  method: 'POST',
                  body: JSON.stringify({
                    accountingCenterId: centerId,
                    kind: cashForm.kind,
                    amount: cashForm.amount,
                    description: cashForm.description,
                  }),
                })
                setMsg('Запис додано')
                await loadBook()
              } catch (ex) {
                setErr(ex instanceof Error ? ex.message : 'Помилка')
              }
            }}
          >
            <h3 style={{ marginTop: 0 }}>Новий запис</h3>
            <select value={centerId} onChange={(e) => setCenterId(e.target.value)}>
              {centers.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
            <select value={cashForm.kind} onChange={(e) => setCashForm({ ...cashForm, kind: e.target.value })}>
              <option value="in">Надходження</option>
              <option value="out">Витрата</option>
              <option value="collection">Інкасація</option>
            </select>
            <input
              type="number"
              step="0.01"
              placeholder="Сума"
              value={cashForm.amount}
              onChange={(e) => setCashForm({ ...cashForm, amount: Number(e.target.value) })}
            />
            <input
              placeholder="Опис"
              value={cashForm.description}
              onChange={(e) => setCashForm({ ...cashForm, description: e.target.value })}
            />
            <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>
              Зберегти
            </button>
          </form>
          <div className="card" style={{ padding: 0 }}>
            <div style={{ padding: 12 }}>
              <strong>
                In {money(book?.totalIn || 0)} · Out {money(book?.totalOut || 0)} · Δ {money(book?.balance || 0)}
              </strong>
            </div>
            <table>
              <thead>
                <tr>
                  <th>Дата</th>
                  <th>Тип</th>
                  <th>Сума</th>
                  <th>Опис</th>
                </tr>
              </thead>
              <tbody>
                {(book?.items || []).map((r: any) => (
                  <tr key={r.id}>
                    <td>{new Date(r.entryDate).toLocaleString('uk-UA')}</td>
                    <td>{r.kind}</td>
                    <td>{money(r.amount)}</td>
                    <td className="muted">{r.description}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'settlements' && (
        <div className="grid-2">
          <form
            className="card"
            onSubmit={async (e: FormEvent) => {
              e.preventDefault()
              try {
                await api('/api/finance/settlements', {
                  method: 'POST',
                  body: JSON.stringify({
                    partnerId: setForm.partnerId,
                    amount: setForm.amount,
                    kind: setForm.kind,
                    comment: setForm.comment,
                  }),
                })
                setSettlements(await api('/api/finance/settlements'))
                setMsg('Розрахунок збережено')
              } catch (ex) {
                setErr(ex instanceof Error ? ex.message : 'Помилка')
              }
            }}
          >
            <h3 style={{ marginTop: 0 }}>Оплата / отримання</h3>
            <select required value={setForm.partnerId} onChange={(e) => setSetForm({ ...setForm, partnerId: e.target.value })}>
              <option value="">Партнер…</option>
              {partners.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
            <select value={setForm.kind} onChange={(e) => setSetForm({ ...setForm, kind: e.target.value })}>
              <option value="from_customer">Від клієнта</option>
              <option value="to_supplier">Постачальнику</option>
            </select>
            <input type="number" step="0.01" value={setForm.amount} onChange={(e) => setSetForm({ ...setForm, amount: Number(e.target.value) })} />
            <input value={setForm.comment} onChange={(e) => setSetForm({ ...setForm, comment: e.target.value })} placeholder="Коментар" />
            <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>
              Провести
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              style={{ marginTop: 8, marginLeft: 8 }}
              onClick={async () => setSettlements(await api('/api/finance/settlements'))}
            >
              Оновити список
            </button>
          </form>
          <div className="card" style={{ padding: 0 }}>
            <table>
              <thead>
                <tr>
                  <th>Дата</th>
                  <th>Партнер</th>
                  <th>Тип</th>
                  <th>Сума</th>
                </tr>
              </thead>
              <tbody>
                {settlements.map((s) => (
                  <tr key={s.id}>
                    <td>{new Date(s.createdAt).toLocaleString('uk-UA')}</td>
                    <td>{s.partnerName}</td>
                    <td>{s.kind}</td>
                    <td>{money(s.amount)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'distribute' && (
        <form
          className="card"
          onSubmit={async (e: FormEvent) => {
            e.preventDefault()
            try {
              const products = await api<any[]>('/api/products')
              const productId = dist.productId || products[0]?.id
              if (!productId) throw new Error('Немає товарів')
              const res = await api<any>('/api/warehouse/distribute', {
                method: 'POST',
                body: JSON.stringify({
                  sourceWarehouseId: dist.source,
                  comment: 'UI розподіл',
                  targets: [
                    {
                      warehouseId: dist.target,
                      lines: [{ productId, quantity: dist.qty }],
                    },
                  ],
                }),
              })
              setMsg(`Створено документів: ${res.count}`)
            } catch (ex) {
              setErr(ex instanceof Error ? ex.message : 'Помилка')
            }
          }}
        >
          <h3 style={{ marginTop: 0 }}>Розподіл зі складу на точку</h3>
          <label className="field">
            <span className="muted">Зі складу</span>
            <select value={dist.source} onChange={(e) => setDist({ ...dist, source: e.target.value })}>
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name}
                </option>
              ))}
            </select>
          </label>
          <label className="field">
            <span className="muted">На склад</span>
            <select value={dist.target} onChange={(e) => setDist({ ...dist, target: e.target.value })}>
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name}
                </option>
              ))}
            </select>
          </label>
          <input
            placeholder="ProductId (порожньо = перший товар)"
            value={dist.productId}
            onChange={(e) => setDist({ ...dist, productId: e.target.value })}
          />
          <input type="number" min={0.001} step="0.001" value={dist.qty} onChange={(e) => setDist({ ...dist, qty: Number(e.target.value) })} />
          <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>
            Розподілити (transfer)
          </button>
        </form>
      )}
    </div>
  )
}
