import { useEffect, useState } from 'react'
import { api, type Partner, money } from '../api/client'

export function CrmPage() {
  const [partners, setPartners] = useState<Partner[]>([])
  const [selected, setSelected] = useState('')
  const [crm, setCrm] = useState<any>(null)
  const [err, setErr] = useState('')

  useEffect(() => {
    api<Partner[]>('/api/partners?kind=1')
      .then((p) => {
        setPartners(p)
        if (p[0]) setSelected(p[0].id)
      })
      .catch((e) => setErr(e.message))
  }, [])

  useEffect(() => {
    if (!selected) return
    api(`/api/marketing/partners/${selected}/crm`)
      .then(setCrm)
      .catch((e) => setErr(e.message))
  }, [selected])

  return (
    <div>
      <h1 className="page-title">CRM клієнта</h1>
      <p className="page-sub">Історія покупок, бонуси, дисконт</p>
      {err && <div className="error-box">{err}</div>}

      <select value={selected} onChange={(e) => setSelected(e.target.value)} style={{ marginBottom: 12 }}>
        {partners.map((p) => (
          <option key={p.id} value={p.id}>
            {p.name}
          </option>
        ))}
      </select>

      {crm && (
        <>
          <div className="grid-2" style={{ marginBottom: '1rem' }}>
            <div className="card">
              <div className="muted">Клієнт</div>
              <strong>{crm.partner.name}</strong>
              <div>Картка: {crm.partner.discountCardCode || '—'}</div>
              <div>Знижка: {crm.partner.discountPercent}%</div>
              <div>Бонуси: {crm.partner.bonusBalance}</div>
            </div>
            <div className="card">
              <div className="muted">Сума покупок</div>
              <div style={{ fontSize: '1.6rem', fontWeight: 700 }}>{money(crm.totals.salesSum)}</div>
              <div className="muted">Чеків: {crm.totals.checks}</div>
            </div>
          </div>

          <div className="card" style={{ padding: 0, marginBottom: '1rem' }}>
            <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>Продажі</h3>
            <table>
              <thead>
                <tr>
                  <th>Номер</th>
                  <th>Дата</th>
                  <th>Сума</th>
                  <th>Бонус +</th>
                  <th>Фіскал</th>
                </tr>
              </thead>
              <tbody>
                {crm.sales.map((s: any) => (
                  <tr key={s.id}>
                    <td>{s.number}</td>
                    <td>{new Date(s.documentDate).toLocaleString('uk-UA')}</td>
                    <td>{s.totalAmount}</td>
                    <td>{s.bonusEarned}</td>
                    <td>{s.fiscalStatus}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="card" style={{ padding: 0 }}>
            <h3 style={{ padding: '1rem 1rem 0', margin: 0 }}>Бонусний журнал</h3>
            <table>
              <thead>
                <tr>
                  <th>Дата</th>
                  <th>Сума</th>
                  <th>Причина</th>
                </tr>
              </thead>
              <tbody>
                {crm.bonuses.map((b: any) => (
                  <tr key={b.id}>
                    <td>{new Date(b.createdAt).toLocaleString('uk-UA')}</td>
                    <td>{b.amount}</td>
                    <td>{b.reason}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </div>
  )
}
