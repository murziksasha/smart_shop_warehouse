import { useEffect, useState } from 'react'
import { api, type Doc, DocTypeLabel, money } from '../api/client'

export function DocumentsPage() {
  const [items, setItems] = useState<Doc[]>([])
  const [type, setType] = useState<string>('')
  const [error, setError] = useState('')
  const [printMsg, setPrintMsg] = useState('')

  async function load(t = type) {
    const q = t ? `?type=${t}&take=100` : '?take=100'
    setItems(await api<Doc[]>(`/api/documents${q}`))
  }

  useEffect(() => {
    load().catch((e) => setError(e.message))
  }, [])

  async function print(id: string) {
    setPrintMsg('')
    try {
      const res = await api<{ sentToAgent: boolean; agentStatus?: string }>(`/api/print/receipt/${id}`, {
        method: 'POST',
      })
      setPrintMsg(res.sentToAgent ? 'Надіслано на друк' : `Спул (agent: ${res.agentStatus})`)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Документи</h1>
      <p className="page-sub">Журнал складських і касових документів</p>
      {error && <div className="error-box">{error}</div>}
      {printMsg && <div className="card" style={{ marginBottom: '1rem' }}>{printMsg}</div>}

      <div className="toolbar">
        <select
          value={type}
          onChange={(e) => {
            setType(e.target.value)
            load(e.target.value).catch((er) => setError(er.message))
          }}
        >
          <option value="">Усі типи</option>
          {Object.entries(DocTypeLabel).map(([k, v]) => (
            <option key={k} value={k}>
              {v}
            </option>
          ))}
        </select>
        <button className="btn btn-ghost" type="button" onClick={() => load()}>
          Оновити
        </button>
      </div>

      <div className="card" style={{ padding: 0 }}>
        <table>
          <thead>
            <tr>
              <th>Тип</th>
              <th>Номер</th>
              <th>Дата</th>
              <th>Партнер</th>
              <th>Звʼязок</th>
              <th>Сума</th>
              <th>Статус</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {items.map((d) => (
              <tr key={d.id}>
                <td>{DocTypeLabel[d.type] || d.type}</td>
                <td>{d.number}</td>
                <td>{new Date(d.documentDate).toLocaleString('uk-UA')}</td>
                <td>{d.partnerName || '—'}</td>
                <td className="muted">{d.relatedDocumentNumber || '—'}</td>
                <td>{money(d.totalAmount)}</td>
                <td>
                  <span className={d.status === 1 ? 'badge badge-ok' : 'badge badge-draft'}>
                    {d.status === 1 ? 'Проведено' : d.status === 2 ? 'Скасовано' : 'Чернетка'}
                  </span>
                </td>
                <td>
                  {d.type === 2 && d.status === 1 && (
                    <button className="btn btn-ghost" type="button" onClick={() => print(d.id)}>
                      Друк
                    </button>
                  )}
                  {d.status !== 2 && (
                    <button
                      className="btn btn-danger"
                      type="button"
                      onClick={async () => {
                        if (!confirm(`Скасувати/сторно ${d.number}?`)) return
                        try {
                          await api(`/api/documents/${d.id}/cancel`, {
                            method: 'POST',
                            body: JSON.stringify({ reason: 'З UI' }),
                          })
                          await load(type)
                        } catch (e) {
                          setError(e instanceof Error ? e.message : 'Помилка')
                        }
                      }}
                    >
                      Сторно
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {items.length === 0 && <div className="empty">Документів ще немає</div>}
      </div>
    </div>
  )
}
