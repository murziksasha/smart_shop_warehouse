import { useEffect, useState, type FormEvent } from 'react'
import { api, downloadAuthed } from '../api/client'

type Backup = { fileName: string; createdAt: string; sizeBytes: number }
type UserRow = { id: string; login: string; displayName: string; roleCode: string; roleName: string; isActive: boolean }
type Role = { id: string; code: string; name: string }
type Audit = { id: string; action: string; entityType: string; entityId?: string; details?: string; createdAt: string }

export function SettingsPage() {
  const [tab, setTab] = useState<
    'system' | 'backup' | 'import' | 'users' | 'audit' | 'prro' | 'offline' | 'integrations'
  >('system')
  const [prro, setPrro] = useState<any>(null)
  const [offline, setOffline] = useState<any[]>([])
  const [health, setHealth] = useState<Record<string, unknown> | null>(null)
  const [sys, setSys] = useState<any>(null)
  const [smoke, setSmoke] = useState<any>(null)
  const [agent, setAgent] = useState('не перевірено')
  const [backups, setBackups] = useState<Backup[]>([])
  const [autoBackup, setAutoBackup] = useState<Record<string, string>>({})
  const [integrations, setIntegrations] = useState<any>(null)
  const [users, setUsers] = useState<UserRow[]>([])
  const [roles, setRoles] = useState<Role[]>([])
  const [audit, setAudit] = useState<Audit[]>([])
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')
  const [newUser, setNewUser] = useState({ login: '', displayName: '', password: '', roleCode: 'cashier' })

  async function refresh() {
    setErr('')
    try {
      setHealth(await api('/api/health'))
      try {
        const a = await fetch('http://127.0.0.1:5088/health').then((r) => r.json())
        setAgent(a.status === 'ok' ? `ok · ${a.app} · ${a.version || ''}` : 'error')
      } catch {
        setAgent('не запущено (порт 5088)')
      }
      setBackups(await api('/api/backup'))
      setUsers(await api('/api/users'))
      setRoles(await api('/api/users/roles'))
      setAudit(await api('/api/audit?take=100'))
      setPrro(await api('/api/prro/settings'))
      setOffline(await api('/api/offline/queue'))
      try {
        setSys(await api('/api/system/status'))
        setAutoBackup(await api('/api/backup/auto'))
        setIntegrations(await api('/api/integrations/settings'))
      } catch {
        /* older perms */
      }
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  useEffect(() => {
    refresh()
  }, [])

  async function createBackup() {
    setMsg('')
    try {
      const b = await api<Backup>('/api/backup', { method: 'POST' })
      setMsg(`Бекап ${b.fileName} створено`)
      setBackups(await api('/api/backup'))
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function restore(fileName: string) {
    if (!confirm(`Відновити базу з ${fileName}?`)) return
    try {
      await api('/api/backup/restore', { method: 'POST', body: JSON.stringify({ fileName }) })
      setMsg('Базу відновлено. Перезапустіть сервер.')
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function importFile(kind: 'products' | 'partners', file: File) {
    setMsg('')
    setErr('')
    const text = await file.text()
    const res = await api<{ created: number; updated: number }>(`/api/import-export/${kind}.csv`, {
      method: 'POST',
      body: text,
      headers: { 'Content-Type': 'text/csv; charset=utf-8' },
    })
    setMsg(`Імпорт ${kind}: створено ${res.created}, оновлено ${res.updated}`)
  }

  async function createUser(e: FormEvent) {
    e.preventDefault()
    try {
      await api('/api/users', { method: 'POST', body: JSON.stringify(newUser) })
      setMsg('Користувача створено')
      setNewUser({ login: '', displayName: '', password: '', roleCode: 'cashier' })
      setUsers(await api('/api/users'))
    } catch (er) {
      setErr(er instanceof Error ? er.message : 'Помилка')
    }
  }

  return (
    <div>
      <h1 className="page-title">Налаштування</h1>
      <p className="page-sub">Система, бекап, імпорт/експорт, користувачі, журнал</p>
      {err && <div className="error-box">{err}</div>}
      {msg && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{msg}</div>}

      <div className="toolbar">
        {(
          [
            ['system', 'Система'],
            ['backup', 'Бекап'],
            ['import', 'Імпорт/експорт'],
            ['users', 'Користувачі'],
            ['audit', 'Журнал'],
            ['prro', 'пРРО'],
            ['integrations', 'Інтеграції'],
            ['offline', 'Офлайн-черга'],
          ] as const
        ).map(([k, label]) => (
          <button key={k} className={`btn ${tab === k ? 'btn-primary' : 'btn-ghost'}`} type="button" onClick={() => setTab(k)}>
            {label}
          </button>
        ))}
        <button className="btn btn-ghost" type="button" onClick={refresh}>
          Оновити
        </button>
      </div>

      {tab === 'system' && (
        <div className="grid-2">
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Сервер</h3>
            <pre style={{ margin: 0, whiteSpace: 'pre-wrap', color: 'var(--text-muted)', fontSize: '0.85rem' }}>
              {health ? JSON.stringify(health, null, 2) : 'немає даних'}
            </pre>
            {sys && (
              <p className="muted" style={{ marginTop: 8 }}>
                Schema {sys.schemaVersion} · товарів {sys.productCount} · документів {sys.docCount}
              </p>
            )}
            <button
              className="btn btn-ghost"
              type="button"
              style={{ marginTop: 8 }}
              onClick={async () => {
                try {
                  setSmoke(await api('/api/system/smoke'))
                } catch (e) {
                  setErr(e instanceof Error ? e.message : 'Smoke fail')
                }
              }}
            >
              Smoke self-check
            </button>
            {smoke && (
              <pre style={{ fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                {JSON.stringify(smoke, null, 2)}
              </pre>
            )}
          </div>
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Hardware Agent</h3>
            <p>
              Статус: <strong>{agent}</strong>
            </p>
            <p className="muted" style={{ fontSize: '0.9rem' }}>
              Друк чеків/етикеток: <code>dotnet run --project agent</code>
              <br />
              Спул: <code>%ProgramData%\SoftForTorg\print-spool</code>
            </p>
          </div>
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Режим БД</h3>
            <p className="muted">
              SQLite за замовчуванням. Для LAN — PostgreSQL у <code>appsettings.json</code> або Docker Compose.
            </p>
          </div>
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Мова / версія</h3>
            <p>Українська · SoftForTorg v2.1 (хвиля 13)</p>
          </div>
        </div>
      )}

      {tab === 'backup' && (
        <div className="card">
          <div className="toolbar">
            <button className="btn btn-primary" type="button" onClick={createBackup}>
              Створити архів
            </button>
          </div>
          <div className="card" style={{ marginBottom: '1rem', background: 'transparent' }}>
            <h3 style={{ marginTop: 0 }}>Автобекап (хвиля 7)</h3>
            <div className="toolbar">
              <label style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
                <input
                  type="checkbox"
                  checked={autoBackup['backup.auto.enabled'] !== 'false'}
                  onChange={(e) =>
                    setAutoBackup((s) => ({ ...s, 'backup.auto.enabled': e.target.checked ? 'true' : 'false' }))
                  }
                />
                Увімкнено
              </label>
              <label className="field">
                <span className="muted">Година UTC</span>
                <input
                  type="number"
                  min={0}
                  max={23}
                  value={Number(autoBackup['backup.auto.hourUtc'] || 2)}
                  onChange={(e) => setAutoBackup((s) => ({ ...s, 'backup.auto.hourUtc': e.target.value }))}
                  style={{ width: 80 }}
                />
              </label>
              <label className="field">
                <span className="muted">Зберігати днів</span>
                <input
                  type="number"
                  min={1}
                  max={365}
                  value={Number(autoBackup['backup.auto.keepDays'] || 14)}
                  onChange={(e) => setAutoBackup((s) => ({ ...s, 'backup.auto.keepDays': e.target.value }))}
                  style={{ width: 80 }}
                />
              </label>
              <button
                className="btn btn-ghost"
                type="button"
                onClick={async () => {
                  try {
                    setAutoBackup(
                      await api('/api/backup/auto', {
                        method: 'PUT',
                        body: JSON.stringify({
                          enabled: autoBackup['backup.auto.enabled'] !== 'false',
                          hourUtc: Number(autoBackup['backup.auto.hourUtc'] || 2),
                          keepDays: Number(autoBackup['backup.auto.keepDays'] || 14),
                        }),
                      }),
                    )
                    setMsg('Автобекап збережено')
                  } catch (e) {
                    setErr(e instanceof Error ? e.message : 'Помилка')
                  }
                }}
              >
                Зберегти розклад
              </button>
              <button
                className="btn btn-ghost"
                type="button"
                onClick={async () => {
                  const r = await api<{ removed: number }>('/api/backup/prune?keepDays=14', { method: 'POST' })
                  setMsg(`Видалено старих: ${r.removed}`)
                  setBackups(await api('/api/backup'))
                }}
              >
                Очистити старі
              </button>
            </div>
            {autoBackup['backup.auto.lastRunUtc'] && (
              <p className="muted">Останній авто: {new Date(autoBackup['backup.auto.lastRunUtc']).toLocaleString('uk-UA')}</p>
            )}
          </div>
          <table>
            <thead>
              <tr>
                <th>Файл</th>
                <th>Дата</th>
                <th>Розмір</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {backups.map((b) => (
                <tr key={b.fileName}>
                  <td>
                    <code>{b.fileName}</code>
                  </td>
                  <td>{new Date(b.createdAt).toLocaleString('uk-UA')}</td>
                  <td>{(b.sizeBytes / 1024).toFixed(1)} KB</td>
                  <td>
                    <button className="btn btn-ghost" type="button" onClick={() => restore(b.fileName)}>
                      Відновити
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {backups.length === 0 && <div className="empty">Бекапів ще немає</div>}
        </div>
      )}

      {tab === 'import' && (
        <div className="grid-2">
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Товари (CSV / Excel)</h3>
            <div className="toolbar">
              <button className="btn btn-ghost" type="button" onClick={() => downloadAuthed('/api/import-export/products.csv', 'products.csv')}>
                Експорт
              </button>
              <label className="btn btn-primary">
                Імпорт
                <input
                  type="file"
                  accept=".csv,text/csv"
                  hidden
                  onChange={(e) => e.target.files?.[0] && importFile('products', e.target.files[0])}
                />
              </label>
            </div>
            <p className="muted" style={{ fontSize: '0.85rem' }}>
              Колонки: Barcode;Article;Name;Unit;PurchasePrice;RetailPrice;WholesalePrice;ProductType;IsService
            </p>
          </div>
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Партнери (CSV)</h3>
            <div className="toolbar">
              <button className="btn btn-ghost" type="button" onClick={() => downloadAuthed('/api/import-export/partners.csv', 'partners.csv')}>
                Експорт
              </button>
              <label className="btn btn-primary">
                Імпорт
                <input
                  type="file"
                  accept=".csv,text/csv"
                  hidden
                  onChange={(e) => e.target.files?.[0] && importFile('partners', e.target.files[0])}
                />
              </label>
            </div>
          </div>
        </div>
      )}

      {tab === 'users' && (
        <div>
          <form className="card" onSubmit={createUser} style={{ marginBottom: '1rem' }}>
            <h3 style={{ marginTop: 0 }}>Новий користувач</h3>
            <div className="grid-2">
              <input placeholder="Логін" required value={newUser.login} onChange={(e) => setNewUser({ ...newUser, login: e.target.value })} />
              <input placeholder="ПІБ" required value={newUser.displayName} onChange={(e) => setNewUser({ ...newUser, displayName: e.target.value })} />
              <input placeholder="Пароль" type="password" required value={newUser.password} onChange={(e) => setNewUser({ ...newUser, password: e.target.value })} />
              <select value={newUser.roleCode} onChange={(e) => setNewUser({ ...newUser, roleCode: e.target.value })}>
                {roles.map((r) => (
                  <option key={r.code} value={r.code}>
                    {r.name}
                  </option>
                ))}
              </select>
            </div>
            <button className="btn btn-success" type="submit" style={{ marginTop: '0.75rem' }}>
              Створити
            </button>
          </form>
          <div className="card" style={{ padding: 0 }}>
            <table>
              <thead>
                <tr>
                  <th>Логін</th>
                  <th>Імʼя</th>
                  <th>Роль</th>
                  <th>Активний</th>
                </tr>
              </thead>
              <tbody>
                {users.map((u) => (
                  <tr key={u.id}>
                    <td>{u.login}</td>
                    <td>{u.displayName}</td>
                    <td>{u.roleName}</td>
                    <td>{u.isActive ? 'так' : 'ні'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'audit' && (
        <div>
          <div className="toolbar" style={{ marginBottom: '0.75rem' }}>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={() => downloadAuthed('/api/audit/export?take=5000', `audit-${Date.now()}.csv`)}
            >
              Експорт CSV
            </button>
            <button className="btn btn-ghost" type="button" onClick={() => refresh()}>
              Оновити
            </button>
          </div>
          <div className="card" style={{ padding: 0 }}>
            <table>
              <thead>
                <tr>
                  <th>Час</th>
                  <th>Дія</th>
                  <th>Сутність</th>
                  <th>Деталі</th>
                </tr>
              </thead>
              <tbody>
                {audit.map((a) => (
                  <tr key={a.id}>
                    <td>{new Date(a.createdAt).toLocaleString('uk-UA')}</td>
                    <td>{a.action}</td>
                    <td>
                      {a.entityType} {a.entityId ? `· ${a.entityId.slice(0, 8)}` : ''}
                    </td>
                    <td className="muted">{a.details}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === 'prro' && prro && (
        <div className="card">
          <h3 style={{ marginTop: 0 }}>Програмний РРО</h3>
          <p className="muted">
            Mock — dev. Checkbox: license key; Live mode — реальний HTTP API (хвиля 8).
          </p>
          <label style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
            <input
              type="checkbox"
              checked={prro.enabled}
              onChange={(e) => setPrro({ ...prro, enabled: e.target.checked })}
            />
            Увімкнено
          </label>
          <div className="grid-2" style={{ marginTop: 8 }}>
            <label className="field">
              <span className="muted">Провайдер</span>
              <select value={prro.provider || 'Mock'} onChange={(e) => setPrro({ ...prro, provider: e.target.value })}>
                <option value="Mock">Mock</option>
                <option value="Checkbox">Checkbox</option>
              </select>
            </label>
            <input value={prro.cashierName || ''} onChange={(e) => setPrro({ ...prro, cashierName: e.target.value })} placeholder="Касир" />
            <input value={prro.pointName || ''} onChange={(e) => setPrro({ ...prro, pointName: e.target.value })} placeholder="Точка" />
            <input
              value={prro.licenseKey || ''}
              onChange={(e) => setPrro({ ...prro, licenseKey: e.target.value })}
              placeholder="License key (Checkbox)"
            />
            <input
              value={prro.cashierLogin || ''}
              onChange={(e) => setPrro({ ...prro, cashierLogin: e.target.value })}
              placeholder="Логін касира Checkbox"
            />
            <input
              type="password"
              value={prro.cashierPin || ''}
              onChange={(e) => setPrro({ ...prro, cashierPin: e.target.value })}
              placeholder="PIN / пароль касира"
            />
            <input
              value={prro.apiBaseUrl || ''}
              onChange={(e) => setPrro({ ...prro, apiBaseUrl: e.target.value })}
              placeholder="API base (порожньо = api.checkbox.in.ua)"
            />
            <input
              type="number"
              value={prro.bonusPercent ?? 1}
              onChange={(e) => setPrro({ ...prro, bonusPercent: Number(e.target.value) })}
              placeholder="% бонусів"
            />
          </div>
          <label style={{ display: 'flex', gap: 8, marginTop: 8, alignItems: 'center' }}>
            <input
              type="checkbox"
              checked={prro.autoFiscalizeSales}
              onChange={(e) => setPrro({ ...prro, autoFiscalizeSales: e.target.checked })}
            />
            Автофіскалізація продажів
          </label>
          <label style={{ display: 'flex', gap: 8, marginTop: 8, alignItems: 'center' }}>
            <input
              type="checkbox"
              checked={!!prro.liveMode}
              onChange={(e) => setPrro({ ...prro, liveMode: e.target.checked })}
            />
            Live mode (signin + sell HTTP)
          </label>
          <label style={{ display: 'flex', gap: 8, marginTop: 8, alignItems: 'center' }}>
            <input
              type="checkbox"
              checked={prro.blockSaleOnFiscalFail !== false}
              onChange={(e) => setPrro({ ...prro, blockSaleOnFiscalFail: e.target.checked })}
            />
            Блокувати продаж при помилці фіскалу (Live) — хвиля 19
          </label>
          <p className="muted" style={{ fontSize: '0.85rem', marginTop: 4 }}>
            У Live mode при fail Checkbox продаж відкочується (залишок не змінюється). Для пілоту залиште увімкненим.
          </p>
          <div className="toolbar" style={{ marginTop: 12 }}>
            <button
              className="btn btn-primary"
              type="button"
              onClick={async () => {
                await api('/api/prro/settings', { method: 'PUT', body: JSON.stringify(prro) })
                setMsg('пРРО збережено')
              }}
            >
              Зберегти
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => {
                try {
                  const r = await api<any>('/api/prro/checkbox/signin', { method: 'POST' })
                  setMsg(
                    r.ok
                      ? 'Checkbox: вхід касира успішний (токен отримано).'
                      : r.error || 'Checkbox: не вдалося увійти. Перевірте login/PIN і license key.',
                  )
                  if (!r.ok) setErr(r.error || 'Sign-in fail')
                  else setErr('')
                } catch (e) {
                  setErr(e instanceof Error ? e.message : 'Sign-in error')
                }
              }}
            >
              Sign-in Checkbox
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => {
                try {
                  const r = await api<any>('/api/prro/checkbox/ping', { method: 'POST' })
                  if (r.mode === 'simulate') {
                    setMsg(r.message || 'Mock: LiveMode вимкнено')
                    setErr('')
                  } else if (r.ok) {
                    setMsg('Checkbox ping OK — зв’язок і sign-in працюють.')
                    setErr('')
                  } else {
                    setMsg('')
                    setErr(r.error || r.message || JSON.stringify(r))
                  }
                } catch (e) {
                  setErr(e instanceof Error ? e.message : 'Ping error')
                }
              }}
            >
              Ping Checkbox
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => {
                try {
                  const r = await api<any>('/api/prro/checkbox/shift')
                  setMsg(
                    r.mode === 'simulate'
                      ? 'Mock: статус фіскальної зміни N/A (увімкніть Live mode)'
                      : `Checkbox зміна: ${r.status || '—'}${r.error ? ' · ' + r.error : ''}`,
                  )
                  if (r.error) setErr(r.error)
                  else setErr('')
                } catch (e) {
                  setErr(e instanceof Error ? e.message : 'Shift status error')
                }
              }}
            >
              Статус зміни
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => {
                try {
                  const r = await api<any>('/api/prro/checkbox/shift/open', { method: 'POST' })
                  setMsg(r.message || 'Зміну Checkbox відкрито (або вже відкрита)')
                  setErr('')
                } catch (e) {
                  setErr(e instanceof Error ? e.message : 'Open shift error')
                }
              }}
            >
              Відкрити зміну
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => {
                try {
                  const r = await api<any>('/api/prro/checkbox/shift/close', { method: 'POST' })
                  setMsg(r.message || 'Зміну Checkbox закрито')
                  setErr('')
                } catch (e) {
                  setErr(e instanceof Error ? e.message : 'Close shift error')
                }
              }}
            >
              Закрити зміну
            </button>
          </div>
        </div>
      )}

      {tab === 'integrations' && integrations && (
        <div className="card">
          <h3 style={{ marginTop: 0 }}>Ключі інтеграцій (НП, банк, SMS)</h3>
          <label style={{ display: 'flex', gap: 8, alignItems: 'center', marginBottom: 8 }}>
            <input
              type="checkbox"
              checked={!!integrations.useMockIntegrations}
              onChange={(e) => setIntegrations({ ...integrations, useMockIntegrations: e.target.checked })}
            />
            Режим mock (без реальних API)
          </label>
          <div className="grid-2">
            <input
              placeholder="Nova Poshta API key"
              value={integrations.novaPoshtaApiKey || ''}
              onChange={(e) => setIntegrations({ ...integrations, novaPoshtaApiKey: e.target.value })}
            />
            <input
              placeholder="НП CitySender Ref (відправник)"
              value={integrations.novaPoshtaSenderCity || ''}
              onChange={(e) => setIntegrations({ ...integrations, novaPoshtaSenderCity: e.target.value })}
            />
            <input
              placeholder="НП SenderAddress Ref (відділення)"
              value={integrations.novaPoshtaSenderWarehouse || ''}
              onChange={(e) => setIntegrations({ ...integrations, novaPoshtaSenderWarehouse: e.target.value })}
            />
            <input
              placeholder="Укрпошта token"
              value={integrations.ukrPoshtaToken || ''}
              onChange={(e) => setIntegrations({ ...integrations, ukrPoshtaToken: e.target.value })}
            />
            <input
              placeholder="SMS API key"
              value={integrations.smsApiKey || ''}
              onChange={(e) => setIntegrations({ ...integrations, smsApiKey: e.target.value })}
            />
            <input
              placeholder="Email from"
              value={integrations.emailFrom || ''}
              onChange={(e) => setIntegrations({ ...integrations, emailFrom: e.target.value })}
            />
            <input
              placeholder="Приват24 token"
              value={integrations.privatToken || ''}
              onChange={(e) => setIntegrations({ ...integrations, privatToken: e.target.value })}
            />
            <input
              placeholder="Monobank token"
              value={integrations.monobankToken || ''}
              onChange={(e) => setIntegrations({ ...integrations, monobankToken: e.target.value })}
            />
          </div>
          <button
            className="btn btn-primary"
            type="button"
            style={{ marginTop: 12 }}
            onClick={async () => {
              setIntegrations(
                await api('/api/integrations/settings', {
                  method: 'PUT',
                  body: JSON.stringify(integrations),
                }),
              )
              setMsg('Інтеграції збережено')
            }}
          >
            Зберегти інтеграції
          </button>
        </div>
      )}
      {tab === 'integrations' && !integrations && (
        <div className="empty">Немає доступу або завантажте «Оновити»</div>
      )}

      {tab === 'offline' && (
        <div className="card" style={{ padding: 0 }}>
          <div className="toolbar" style={{ padding: '1rem' }}>
            <button
              className="btn btn-ghost"
              type="button"
              onClick={async () => {
                await api('/api/offline/process', { method: 'POST' })
                setOffline(await api('/api/offline/queue'))
                setMsg('Чергу оброблено')
              }}
            >
              Обробити pending
            </button>
          </div>
          <table>
            <thead>
              <tr>
                <th>Ключ</th>
                <th>Статус</th>
                <th>Документ</th>
                <th>Помилка</th>
              </tr>
            </thead>
            <tbody>
              {offline.map((o) => (
                <tr key={o.id}>
                  <td>
                    <code>{o.clientKey}</code>
                  </td>
                  <td>{o.status}</td>
                  <td>{o.resultDocumentId || '—'}</td>
                  <td className="muted">{o.error}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {offline.length === 0 && <div className="empty">Черга порожня</div>}
        </div>
      )}
    </div>
  )
}
