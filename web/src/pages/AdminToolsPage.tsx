import { useEffect, useState } from 'react'
import { api, downloadAuthed, money, type Warehouse } from '../api/client'

export function AdminToolsPage() {
  const [tab, setTab] = useState<'sync' | 'integrity' | 'diagnostics' | 'stations' | 'about'>('diagnostics')
  const [stations, setStations] = useState<any[]>([])
  const [stForm, setStForm] = useState({ code: 'POS1', name: 'Каса 1', agentUrl: 'http://127.0.0.1:5088' })
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [wh, setWh] = useState('')
  const [integrity, setIntegrity] = useState<any>(null)
  const [diag, setDiag] = useState<any>(null)
  const [about, setAbout] = useState<any>(null)
  const [updates, setUpdates] = useState<any>(null)
  const [cashier, setCashier] = useState<any>(null)
  const [archived, setArchived] = useState<any[]>([])

  useEffect(() => {
    api<Warehouse[]>('/api/warehouse/warehouses')
      .then((w) => {
        setWarehouses(w)
        if (w[0]) setWh(w[0].id)
      })
      .catch(() => {})
    api('/api/system/about').then(setAbout).catch(() => {})
    api('/api/system/updates').then(setUpdates).catch(() => {})
  }, [])

  async function loadIntegrity() {
    setErr('')
    try {
      setIntegrity(await api('/api/system/integrity'))
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function loadDiag() {
    setErr('')
    try {
      setDiag(await api('/api/system/diagnostics'))
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function exportCatalog() {
    const data = await api('/api/sync/catalog/export')
    const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' })
    const a = document.createElement('a')
    a.href = URL.createObjectURL(blob)
    a.download = `catalog-${Date.now()}.json`
    a.click()
    setMsg('Каталог експортовано')
  }

  async function importCatalog(file: File) {
    setErr('')
    try {
      const text = await file.text()
      const json = JSON.parse(text)
      const res = await api<{ created: number; updated: number }>('/api/sync/catalog/import?updateExisting=true', {
        method: 'POST',
        body: JSON.stringify(json),
      })
      setMsg(`Імпорт: +${res.created} / ~${res.updated}`)
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка імпорту')
    }
  }

  return (
    <div>
      <h1 className="page-title">Адмін / хвилі 10–12</h1>
      <p className="page-sub">Синхронізація, цілісність, діагностика, реліз 2.0</p>
      {err && <div className="error-box">{err}</div>}
      {msg && (
        <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>
          {msg}
        </div>
      )}

      <div className="toolbar">
        {(
          [
            ['diagnostics', 'Діагностика'],
            ['sync', 'Синхронізація'],
            ['integrity', 'Цілісність'],
            ['stations', 'Каси/станції'],
            ['about', 'Про програму'],
          ] as const
        ).map(([k, label]) => (
          <button key={k} className={`btn ${tab === k ? 'btn-primary' : 'btn-ghost'}`} type="button" onClick={() => setTab(k)}>
            {label}
          </button>
        ))}
      </div>

      {tab === 'sync' && (
        <div className="grid-2">
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Каталог (мережа точок)</h3>
            <p className="muted">Експорт/імпорт товарів і видів між магазинами (JSON).</p>
            <div className="toolbar">
              <button className="btn btn-primary" type="button" onClick={exportCatalog}>
                Експорт каталогу
              </button>
              <label className="btn btn-ghost">
                Імпорт JSON
                <input
                  type="file"
                  accept="application/json,.json"
                  hidden
                  onChange={(e) => e.target.files?.[0] && importCatalog(e.target.files[0])}
                />
              </label>
            </div>
          </div>
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Залишки складу</h3>
            <select value={wh} onChange={(e) => setWh(e.target.value)}>
              {warehouses.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.name}
                </option>
              ))}
            </select>
            <button
              className="btn btn-ghost"
              type="button"
              style={{ marginTop: 8 }}
              onClick={async () => {
                const data = await api(`/api/sync/stock/export?warehouseId=${wh}`)
                const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' })
                const a = document.createElement('a')
                a.href = URL.createObjectURL(blob)
                a.download = `stock-${Date.now()}.json`
                a.click()
                setMsg('Залишки експортовано')
              }}
            >
              Експорт залишків
            </button>
          </div>
        </div>
      )}

      {tab === 'integrity' && (
        <div className="card">
          <div className="toolbar">
            <button className="btn btn-primary" type="button" onClick={loadIntegrity}>
              Запустити перевірку
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => {
                setCashier(await api('/api/reports/sales-by-cashier'))
              }}
            >
              Продажі по касирах
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => setArchived(await api('/api/products/archived'))}
            >
              Архів товарів
            </button>
          </div>
          {integrity && (
            <div style={{ marginTop: 12 }}>
              <strong>{integrity.ok ? 'OK' : 'Є проблеми'}</strong> · {integrity.issueCount} знахідок
              <ul>
                {(integrity.issues || []).map((i: any, idx: number) => (
                  <li key={idx}>
                    <span className="badge">{i.severity || i.Severity}</span> {i.message || i.Message}
                  </li>
                ))}
              </ul>
            </div>
          )}
          {cashier?.rows && (
            <table style={{ marginTop: 16 }}>
              <thead>
                <tr>
                  <th>Касир</th>
                  <th>Чеків</th>
                  <th>Сума</th>
                </tr>
              </thead>
              <tbody>
                {cashier.rows.map((r: any) => (
                  <tr key={r.userId}>
                    <td>{r.name}</td>
                    <td>{r.checks}</td>
                    <td>{money(r.total)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          {archived.length > 0 && (
            <div style={{ marginTop: 16 }}>
              <strong>Архів ({archived.length})</strong>
              <ul>
                {archived.map((p) => (
                  <li key={p.id}>
                    {p.name}{' '}
                    <button
                      className="btn btn-ghost"
                      type="button"
                      onClick={async () => {
                        await api(`/api/products/${p.id}/restore`, { method: 'POST' })
                        setArchived(await api('/api/products/archived'))
                        setMsg('Відновлено')
                      }}
                    >
                      Відновити
                    </button>
                  </li>
                ))}
              </ul>
            </div>
          )}
        </div>
      )}

      {tab === 'diagnostics' && (
        <div className="card">
          <div className="toolbar">
            <button className="btn btn-primary" type="button" onClick={loadDiag}>
              Повна діагностика
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => {
                const r = await api<{ message: string }>('/api/system/vacuum', { method: 'POST' })
                setMsg(r.message)
              }}
            >
              SQLite VACUUM
            </button>
            <button className="btn btn-ghost" type="button" onClick={() => downloadAuthed('/api/audit/export', 'audit.csv')}>
              Audit CSV
            </button>
          </div>
          {updates && (
            <p className="muted">
              Оновлення: {updates.currentVersion} → {updates.latestVersion || '—'}{' '}
              {updates.updateAvailable ? '(є нова)' : '(актуально / без manifest)'}
            </p>
          )}
          {diag && (
            <pre style={{ fontSize: '0.8rem', whiteSpace: 'pre-wrap', color: 'var(--text-muted)' }}>
              {JSON.stringify(diag, null, 2)}
            </pre>
          )}
        </div>
      )}

      {tab === 'stations' && (
        <div className="card">
          <h3 style={{ marginTop: 0 }}>Станції кас (хвиля 13)</h3>
          <div className="toolbar">
            <input placeholder="Код" value={stForm.code} onChange={(e) => setStForm({ ...stForm, code: e.target.value })} />
            <input placeholder="Назва" value={stForm.name} onChange={(e) => setStForm({ ...stForm, name: e.target.value })} />
            <input placeholder="Agent URL" value={stForm.agentUrl} onChange={(e) => setStForm({ ...stForm, agentUrl: e.target.value })} style={{ minWidth: 200 }} />
            <button
              className="btn btn-primary"
              type="button"
              onClick={async () => {
                await api('/api/stations', {
                  method: 'POST',
                  body: JSON.stringify({ ...stForm, isActive: true }),
                })
                setStations(await api('/api/stations'))
                setMsg('Станцію збережено')
              }}
            >
              Зберегти
            </button>
            <button className="btn btn-ghost" type="button" onClick={async () => setStations(await api('/api/stations'))}>
              Оновити
            </button>
          </div>
          <table>
            <thead>
              <tr>
                <th>Код</th>
                <th>Назва</th>
                <th>Agent</th>
                <th>Останній</th>
                <th>Користувач</th>
              </tr>
            </thead>
            <tbody>
              {stations.map((s) => (
                <tr key={s.id}>
                  <td>{s.code}</td>
                  <td>{s.name}</td>
                  <td className="muted">{s.agentUrl || '—'}</td>
                  <td>{s.lastSeenAt ? new Date(s.lastSeenAt).toLocaleString('uk-UA') : '—'}</td>
                  <td>{s.lastUserLogin || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {stations.length === 0 && <div className="empty">Немає станцій — додайте POS1</div>}
        </div>
      )}

      {tab === 'about' && about && (
        <div className="card">
          <h2 style={{ marginTop: 0 }}>{about.product}</h2>
          <p>
            Версія <strong>{about.version}</strong> · хвиля {about.wave} · {about.edition}
          </p>
          <p className="muted">Стек: {(about.stack || []).join(' · ')}</p>
          <p className="muted">{about.license}</p>
        </div>
      )}
    </div>
  )
}
