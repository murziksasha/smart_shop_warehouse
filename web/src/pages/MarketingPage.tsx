import { useEffect, useState, type FormEvent } from 'react'
import { api } from '../api/client'

export function MarketingPage() {
  const [promos, setPromos] = useState<any[]>([])
  const [certs, setCerts] = useState<any[]>([])
  const [amount, setAmount] = useState(500)
  const [err, setErr] = useState('')
  const [ok, setOk] = useState('')
  const [promo, setPromo] = useState({ name: '', kind: 1, value: 10 })

  async function load() {
    setPromos(await api('/api/marketing/promos'))
    setCerts(await api('/api/marketing/certificates'))
  }

  useEffect(() => {
    load().catch((e) => setErr(e.message))
  }, [])

  async function issue(e: FormEvent) {
    e.preventDefault()
    try {
      const c = await api<any>('/api/marketing/certificates', {
        method: 'POST',
        body: JSON.stringify({ amount, expiresAt: new Date(Date.now() + 365 * 864e5).toISOString() }),
      })
      setOk(`Сертифікат ${c.code} на ${c.balance} ₴`)
      await load()
    } catch (ex) {
      setErr(ex instanceof Error ? ex.message : 'Помилка')
    }
  }

  async function savePromo(e: FormEvent) {
    e.preventDefault()
    await api('/api/marketing/promos', {
      method: 'POST',
      body: JSON.stringify({ ...promo, isActive: true }),
    })
    setOk('Акцію збережено')
    await load()
  }

  return (
    <div>
      <h1 className="page-title">Маркетинг</h1>
      <p className="page-sub">Акції, подарункові сертифікати, бонуси</p>
      {err && <div className="error-box">{err}</div>}
      {ok && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{ok}</div>}

      <div className="grid-2">
        <form className="card" onSubmit={savePromo}>
          <h3 style={{ marginTop: 0 }}>Нова акція</h3>
          <input placeholder="Назва" value={promo.name} onChange={(e) => setPromo({ ...promo, name: e.target.value })} required />
          <select value={promo.kind} onChange={(e) => setPromo({ ...promo, kind: Number(e.target.value) })} style={{ marginTop: 8, width: '100%' }}>
            <option value={1}>% знижки</option>
            <option value={2}>Фікс. знижка ₴</option>
            <option value={3}>Фікс. ціна</option>
          </select>
          <input type="number" value={promo.value} onChange={(e) => setPromo({ ...promo, value: Number(e.target.value) })} style={{ marginTop: 8, width: '100%' }} />
          <button className="btn btn-primary" type="submit" style={{ marginTop: 8 }}>
            Зберегти
          </button>
          <ul>
            {promos.map((p) => (
              <li key={p.id}>
                {p.name} · {p.value} {p.isActive ? '✓' : 'off'}
              </li>
            ))}
          </ul>
        </form>

        <form className="card" onSubmit={issue}>
          <h3 style={{ marginTop: 0 }}>Подарунковий сертифікат</h3>
          <input type="number" value={amount} onChange={(e) => setAmount(Number(e.target.value))} />
          <button className="btn btn-success" type="submit" style={{ marginTop: 8 }}>
            Випустити
          </button>
          <table style={{ marginTop: 12, width: '100%' }}>
            <thead>
              <tr>
                <th>Код</th>
                <th>Баланс</th>
                <th>Статус</th>
              </tr>
            </thead>
            <tbody>
              {certs.map((c) => (
                <tr key={c.id}>
                  <td>
                    <code>{c.code}</code>
                  </td>
                  <td>{c.balance}</td>
                  <td>{c.status}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <p className="muted" style={{ fontSize: '0.85rem' }}>
            Демо: GC-DEMO-1000
          </p>
        </form>
      </div>
    </div>
  )
}
