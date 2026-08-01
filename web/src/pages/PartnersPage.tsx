import { useEffect, useState, type FormEvent } from 'react'
import { api, type Partner } from '../api/client'

const kindLabel: Record<number, string> = {
  1: 'Клієнт',
  2: 'Постачальник',
  3: 'Обидва',
}

export function PartnersPage() {
  const [items, setItems] = useState<Partner[]>([])
  const [q, setQ] = useState('')
  const [error, setError] = useState('')
  const [show, setShow] = useState(false)
  const [form, setForm] = useState({
    name: '',
    kind: 1,
    phone: '',
    email: '',
    discountCardCode: '',
    discountPercent: 0,
    address: '',
  })

  async function load(search = q) {
    setItems(await api<Partner[]>(`/api/partners?q=${encodeURIComponent(search)}`))
  }

  useEffect(() => {
    load().catch((e) => setError(e.message))
  }, [])

  async function create(e: FormEvent) {
    e.preventDefault()
    setError('')
    try {
      await api('/api/partners', {
        method: 'POST',
        body: JSON.stringify({
          name: form.name,
          kind: form.kind,
          phone: form.phone || null,
          email: form.email || null,
          address: form.address || null,
          discountCardCode: form.discountCardCode || null,
          discountPercent: form.discountPercent,
          notes: null,
        }),
      })
      setShow(false)
      setForm({ name: '', kind: 1, phone: '', email: '', discountCardCode: '', discountPercent: 0, address: '' })
      await load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Партнери</h1>
      <p className="page-sub">Клієнти, постачальники, дисконтні картки</p>
      {error && <div className="error-box">{error}</div>}

      <div className="toolbar">
        <input
          placeholder="Пошук…"
          value={q}
          onChange={(e) => setQ(e.target.value)}
          onKeyDown={(e) => e.key === 'Enter' && load()}
        />
        <button className="btn btn-ghost" type="button" onClick={() => load()}>
          Знайти
        </button>
        <button className="btn btn-primary" type="button" onClick={() => setShow((v) => !v)}>
          {show ? 'Сховати' : 'Новий партнер'}
        </button>
      </div>

      {show && (
        <form className="card" onSubmit={create} style={{ marginBottom: '1rem' }}>
          <div className="grid-2">
            <input required placeholder="Назва *" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
            <select value={form.kind} onChange={(e) => setForm({ ...form, kind: Number(e.target.value) })}>
              <option value={1}>Клієнт</option>
              <option value={2}>Постачальник</option>
              <option value={3}>Обидва</option>
            </select>
            <input placeholder="Телефон" value={form.phone} onChange={(e) => setForm({ ...form, phone: e.target.value })} />
            <input placeholder="Email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
            <input
              placeholder="Дисконт-картка"
              value={form.discountCardCode}
              onChange={(e) => setForm({ ...form, discountCardCode: e.target.value })}
            />
            <input
              type="number"
              placeholder="% знижки"
              value={form.discountPercent}
              onChange={(e) => setForm({ ...form, discountPercent: Number(e.target.value) })}
            />
            <input
              placeholder="Адреса"
              value={form.address}
              onChange={(e) => setForm({ ...form, address: e.target.value })}
              style={{ gridColumn: '1 / -1' }}
            />
          </div>
          <button className="btn btn-success" type="submit" style={{ marginTop: '0.75rem' }}>
            Зберегти
          </button>
        </form>
      )}

      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th>Назва</th>
              <th>Тип</th>
              <th>Телефон</th>
              <th>Картка</th>
              <th>Знижка %</th>
              <th>Бонуси</th>
            </tr>
          </thead>
          <tbody>
            {items.map((p) => (
              <tr key={p.id}>
                <td>{p.name}</td>
                <td>{kindLabel[p.kind] || p.kind}</td>
                <td className="muted">{p.phone || '—'}</td>
                <td>
                  <code>{p.discountCardCode || '—'}</code>
                </td>
                <td>{p.discountPercent}</td>
                <td>{p.bonusBalance}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}
