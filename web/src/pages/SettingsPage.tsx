import { useEffect, useState, type FormEvent } from 'react'
import { api, downloadAuthed } from '../api/client'
import { useAuth } from '../store/auth'
import { useToast } from '../store/toast'
import { PageHeader } from '../components/PageHeader'
import { useBrand } from '../store/brand'
import {
  clearStationPin,
  getStationPinSet,
  requestSoftLock,
  setStationPin,
} from '../components/SoftLock'
import {
  credentialToJson,
  toCreationOptions,
  webAuthnSupported,
} from '../lib/webauthn'

type Backup = { fileName: string; createdAt: string; sizeBytes: number }
type UserRow = {
  id: string
  login: string
  displayName: string
  roleCode: string
  roleName: string
  isActive: boolean
  lastLoginAt?: string | null
  tokenVersion?: number
}
type RoleTemplate = { code: string; name: string; roleCode: string; description: string }
type Role = { id: string; code: string; name: string }
type Audit = { id: string; action: string; entityType: string; entityId?: string; details?: string; createdAt: string }

export function SettingsPage() {
  const { hasPermission } = useAuth()
  const toast = useToast()
  const brand = useBrand()
  const [tab, setTab] = useState<
    'system' | 'brand' | 'backup' | 'import' | 'users' | 'audit' | 'prro' | 'offline' | 'integrations'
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
  const [roleTemplates, setRoleTemplates] = useState<RoleTemplate[]>([])
  const [userTemplate, setUserTemplate] = useState('')
  const [audit, setAudit] = useState<Audit[]>([])
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')
  const [newUser, setNewUser] = useState({ login: '', displayName: '', password: '', roleCode: 'cashier' })
  const [stationPin, setStationPinInput] = useState('')
  const [pinSet, setPinSet] = useState(getStationPinSet)
  const [totpEnabled, setTotpEnabled] = useState(false)
  const [totpSecret, setTotpSecret] = useState('')
  const [totpUrl, setTotpUrl] = useState('')
  const [totpCode, setTotpCode] = useState('')
  const [totpPwd, setTotpPwd] = useState('')
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null)
  const [recoveryLeft, setRecoveryLeft] = useState(0)
  const [passkeys, setPasskeys] = useState<{ id: string; nickname?: string; createdAt: string }[]>([])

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
      if (hasPermission('backup.manage')) {
        await api<Backup[]>('/api/backup').then(setBackups).catch(() => {})
        await api<Record<string, string>>('/api/backup/auto').then(setAutoBackup).catch(() => {})
      }
      if (hasPermission('users.manage')) {
        await api<UserRow[]>('/api/users').then(setUsers).catch(() => {})
        await api<Role[]>('/api/users/roles').then(setRoles).catch(() => {})
        await api<RoleTemplate[]>('/api/users/role-templates').then(setRoleTemplates).catch(() => {})
      }
      if (hasPermission(['settings.manage', 'users.manage'])) {
        await api<Audit[]>('/api/audit?take=100').then(setAudit).catch(() => {})
      }
      if (hasPermission(['settings.manage', 'fiscal.use', 'pos.use'])) {
        await api<any>('/api/prro/settings').then(setPrro).catch(() => {})
      }
      if (hasPermission(['settings.manage', 'pos.use'])) {
        await api<any[]>('/api/offline/queue').then(setOffline).catch(() => {})
      }
      if (hasPermission('settings.manage')) {
        await api<any>('/api/system/status').then(setSys).catch(() => {})
      }
      if (hasPermission(['integrations.manage', 'settings.manage'])) {
        await api<any>('/api/integrations/settings').then(setIntegrations).catch(() => {})
      }
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  useEffect(() => {
    refresh()
    api<{ enabled: boolean; recoveryCodesRemaining?: number }>('/api/auth/2fa/status')
      .then((s) => {
        setTotpEnabled(!!s.enabled)
        setRecoveryLeft(s.recoveryCodesRemaining ?? 0)
      })
      .catch(() => {})
    api<{ id: string; nickname?: string; createdAt: string }[]>('/api/webauthn/credentials')
      .then(setPasskeys)
      .catch(() => setPasskeys([]))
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
    <div data-testid="settings-page">
      <PageHeader
        title="Налаштування"
        subtitle="Система, бренд, бекап, користувачі, журнал"
        breadcrumbs={[{ label: 'Огляд', to: '/' }, { label: 'Налаштування' }]}
      />
      {err && <div className="error-box">{err}</div>}
      {msg && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{msg}</div>}

      <div className="toolbar">
        {(
          [
            ['system', 'Система'],
            ['brand', 'Бренд'],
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

      {tab === 'system' && webAuthnSupported() && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="webauthn-settings">
          <h3 style={{ marginTop: 0 }}>Passkey / WebAuthn · хвиля 33</h3>
          <p className="muted">Windows Hello, Touch ID, USB-ключ. HTTPS або localhost.</p>
          <button
            type="button"
            className="btn btn-primary"
            data-testid="webauthn-register"
            onClick={async () => {
              try {
                const nick = prompt('Назва ключа', 'Цей ПК') || 'Passkey'
                const optRes = await api<{ options: unknown; nickname: string }>(
                  '/api/webauthn/register/options',
                  { method: 'POST', body: JSON.stringify({ nickname: nick }) },
                )
                const publicKey = toCreationOptions(optRes)
                const cred = (await navigator.credentials.create({ publicKey })) as PublicKeyCredential
                if (!cred) throw new Error('Скасовано')
                await api('/api/webauthn/register', {
                  method: 'POST',
                  body: JSON.stringify({ attestation: credentialToJson(cred), nickname: nick }),
                })
                setPasskeys(await api('/api/webauthn/credentials'))
                toast.success('Passkey додано')
              } catch (e) {
                toast.error(e instanceof Error ? e.message : 'WebAuthn помилка')
              }
            }}
          >
            Зареєструвати passkey
          </button>
          {passkeys.length > 0 && (
            <ul style={{ marginTop: 12 }}>
              {passkeys.map((p) => (
                <li key={p.id} style={{ display: 'flex', gap: 8, alignItems: 'center', marginBottom: 6 }}>
                  <span>
                    {p.nickname || 'Passkey'} · {new Date(p.createdAt).toLocaleString('uk-UA')}
                  </span>
                  <button
                    type="button"
                    className="btn btn-ghost"
                    onClick={async () => {
                      await api(`/api/webauthn/credentials/${p.id}`, { method: 'DELETE' })
                      setPasskeys(await api('/api/webauthn/credentials'))
                      toast.info('Видалено')
                    }}
                  >
                    Видалити
                  </button>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}

      {tab === 'system' && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="totp-settings">
          <h3 style={{ marginTop: 0 }}>2FA (Authenticator) · хвиля 31</h3>
          <p className="muted">
            TOTP (Google Authenticator / Authy). Після увімкнення вхід = пароль + 6-значний код.
          </p>
          <div className="muted" style={{ marginBottom: 8 }}>
            Статус: {totpEnabled ? 'увімкнено' : 'вимкнено'}
          </div>
          {!totpEnabled && !totpSecret && (
            <button
              type="button"
              className="btn btn-primary"
              data-testid="totp-setup"
              onClick={async () => {
                try {
                  const s = await api<{ secret: string; otpauthUrl: string }>('/api/auth/2fa/setup', {
                    method: 'POST',
                  })
                  setTotpSecret(s.secret)
                  setTotpUrl(s.otpauthUrl)
                  toast.info('Відскануйте secret у Authenticator')
                } catch (e) {
                  toast.error(e instanceof Error ? e.message : '2FA setup')
                }
              }}
            >
              Налаштувати 2FA
            </button>
          )}
          {totpSecret && !totpEnabled && (
            <div style={{ marginTop: 8 }}>
              <div className="mono" style={{ wordBreak: 'break-all' }} data-testid="totp-secret">
                {totpSecret}
              </div>
              <p className="muted" style={{ fontSize: '0.8rem' }}>
                otpauth: {totpUrl.slice(0, 80)}…
              </p>
              <div className="toolbar">
                <input
                  placeholder="Код з додатка"
                  value={totpCode}
                  onChange={(e) => setTotpCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                  data-testid="totp-enable-code"
                />
                <button
                  type="button"
                  className="btn btn-success"
                  data-testid="totp-enable"
                  onClick={async () => {
                    try {
                      const res = await api<{ enabled: boolean; recoveryCodes?: string[] }>(
                        '/api/auth/2fa/enable',
                        {
                          method: 'POST',
                          body: JSON.stringify({ code: totpCode }),
                        },
                      )
                      setTotpEnabled(true)
                      setTotpSecret('')
                      setTotpCode('')
                      if (res.recoveryCodes?.length) {
                        setRecoveryCodes(res.recoveryCodes)
                        setRecoveryLeft(res.recoveryCodes.length)
                      }
                      toast.success('2FA увімкнено', 'Збережіть recovery-коди!')
                    } catch (e) {
                      toast.error(e instanceof Error ? e.message : 'Код невірний')
                    }
                  }}
                >
                  Увімкнути
                </button>
              </div>
            </div>
          )}
          {recoveryCodes && recoveryCodes.length > 0 && (
            <div className="card" style={{ marginTop: 12, background: 'var(--bg)' }} data-testid="totp-recovery-codes">
              <strong>Recovery-коди (показуються один раз)</strong>
              <p className="muted" style={{ fontSize: '0.85rem' }}>
                Збережіть у надійному місці. Кожен код — одноразовий.
              </p>
              <pre className="mono" style={{ fontSize: '0.95rem' }}>
                {recoveryCodes.join('\n')}
              </pre>
              <button type="button" className="btn btn-ghost" onClick={() => setRecoveryCodes(null)}>
                Зрозуміло, сховати
              </button>
            </div>
          )}
          {totpEnabled && (
            <>
              <div className="muted" style={{ marginTop: 8 }}>
                Recovery-кодів залишилось: {recoveryLeft}
              </div>
              <div className="toolbar" style={{ marginTop: 8 }}>
                <input
                  placeholder="Код 2FA для нових recovery"
                  value={totpCode}
                  onChange={(e) => setTotpCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                  data-testid="totp-regen-code"
                />
                <button
                  type="button"
                  className="btn btn-ghost"
                  data-testid="totp-regen-recovery"
                  onClick={async () => {
                    try {
                      const res = await api<{ recoveryCodes: string[] }>('/api/auth/2fa/recovery-codes', {
                        method: 'POST',
                        body: JSON.stringify({ code: totpCode }),
                      })
                      setRecoveryCodes(res.recoveryCodes)
                      setRecoveryLeft(res.recoveryCodes?.length ?? 0)
                      setTotpCode('')
                      toast.success('Нові recovery-коди')
                    } catch (e) {
                      toast.error(e instanceof Error ? e.message : 'Помилка')
                    }
                  }}
                >
                  Нові recovery-коди
                </button>
              </div>
              <div className="toolbar" style={{ marginTop: 8 }}>
                <input
                  type="password"
                  placeholder="Пароль"
                  value={totpPwd}
                  onChange={(e) => setTotpPwd(e.target.value)}
                  data-testid="totp-disable-pwd"
                />
                <input
                  placeholder="Код 2FA / recovery"
                  value={totpCode}
                  onChange={(e) => setTotpCode(e.target.value.replace(/[^0-9a-fA-F-]/g, '').slice(0, 12))}
                  data-testid="totp-disable-code"
                />
                <button
                  type="button"
                  className="btn btn-danger"
                  data-testid="totp-disable"
                  onClick={async () => {
                    try {
                      await api('/api/auth/2fa/disable', {
                        method: 'POST',
                        body: JSON.stringify({ password: totpPwd, code: totpCode }),
                      })
                      setTotpEnabled(false)
                      setTotpPwd('')
                      setTotpCode('')
                      setRecoveryLeft(0)
                      setRecoveryCodes(null)
                      toast.success('2FA вимкнено')
                    } catch (e) {
                      toast.error(e instanceof Error ? e.message : 'Не вдалося вимкнути')
                    }
                  }}
                >
                  Вимкнути 2FA
                </button>
              </div>
            </>
          )}
        </div>
      )}

      {tab === 'system' && (
        <div className="card" style={{ marginBottom: '1rem' }} data-testid="station-pin-settings">
          <h3 style={{ marginTop: 0 }}>PIN блокування каси (хвиля 29)</h3>
          <p className="muted">
            Soft-lock без повного logout. Після idle — можна заблокувати вручну. PIN лише на цій станції
            (localStorage).
          </p>
          <div className="toolbar">
            <input
              type="password"
              inputMode="numeric"
              placeholder="Новий PIN (4–8 цифр)"
              value={stationPin}
              onChange={(e) => setStationPinInput(e.target.value.replace(/\D/g, '').slice(0, 8))}
              data-testid="station-pin-input"
              style={{ maxWidth: 200 }}
            />
            <button
              type="button"
              className="btn btn-primary"
              data-testid="station-pin-save"
              onClick={() => {
                try {
                  setStationPin(stationPin)
                  setPinSet(true)
                  setStationPinInput('')
                  toast.success('PIN збережено')
                } catch (e) {
                  toast.error(e instanceof Error ? e.message : 'PIN')
                }
              }}
            >
              Зберегти PIN
            </button>
            {pinSet && (
              <>
                <button type="button" className="btn btn-ghost" onClick={() => requestSoftLock()}>
                  Заблокувати зараз
                </button>
                <button
                  type="button"
                  className="btn btn-danger"
                  onClick={() => {
                    clearStationPin()
                    setPinSet(false)
                    toast.info('PIN знято')
                  }}
                >
                  Видалити PIN
                </button>
              </>
            )}
          </div>
          <div className="muted" style={{ fontSize: '0.85rem' }}>
            Статус: {pinSet ? 'PIN увімкнено' : 'не задано'}
          </div>
        </div>
      )}

      {tab === 'brand' && (
        <div className="card" data-testid="brand-settings">
          <h3 style={{ marginTop: 0 }}>White-label / бренд</h3>
          <p className="muted">
            Назва, ініціали, акцент, логотип — на сервері (усі каси) + локальний кеш. Назва також на чеку.
          </p>
          <div className="grid-2">
            <label className="field">
              <span>Назва</span>
              <input
                value={brand.name}
                onChange={(e) => brand.setBrand({ name: e.target.value })}
                data-testid="brand-name"
              />
            </label>
            <label className="field">
              <span>Ініціали (mark)</span>
              <input
                value={brand.mark}
                maxLength={3}
                onChange={(e) => brand.setBrand({ mark: e.target.value.slice(0, 3) })}
                data-testid="brand-mark"
              />
            </label>
            <label className="field">
              <span>Акцентний колір</span>
              <input
                type="color"
                value={brand.accent || '#3b82f6'}
                onChange={(e) => brand.setBrand({ accent: e.target.value })}
                data-testid="brand-accent"
              />
            </label>
            <label className="field">
              <span>Логотип (зображення)</span>
              <input
                type="file"
                accept="image/*"
                onChange={(e) => {
                  const f = e.target.files?.[0]
                  if (!f) return
                  const reader = new FileReader()
                  reader.onload = () => brand.setBrand({ logoDataUrl: String(reader.result) })
                  reader.readAsDataURL(f)
                }}
              />
            </label>
          </div>
          <div className="toolbar" style={{ marginTop: 12 }}>
            <button type="button" className="btn btn-ghost" onClick={() => brand.resetBrand()}>
              Скинути бренд
            </button>
            <button
              type="button"
              className="btn btn-primary"
              onClick={async () => {
                try {
                  await brand.saveToServer()
                  toast.success('Бренд збережено на сервері', 'Усі каси побачать після оновлення')
                } catch (e) {
                  toast.error(e instanceof Error ? e.message : 'Не вдалося зберегти')
                }
              }}
              data-testid="brand-save"
            >
              Зберегти на сервер
            </button>
          </div>
          <div className="card" style={{ marginTop: 12, background: 'var(--bg)' }}>
            <div style={{ display: 'flex', gap: 12, alignItems: 'center' }}>
              {brand.logoDataUrl ? (
                <img src={brand.logoDataUrl} alt="" style={{ width: 40, height: 40, borderRadius: 8, objectFit: 'cover' }} />
              ) : (
                <div
                  className="brand-mark"
                  style={{
                    width: 40,
                    height: 40,
                    borderRadius: 10,
                    background: brand.accent || 'var(--primary)',
                    display: 'grid',
                    placeItems: 'center',
                    color: '#fff',
                    fontWeight: 800,
                  }}
                >
                  {brand.mark}
                </div>
              )}
              <strong>{brand.name}</strong>
            </div>
          </div>
        </div>
      )}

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
              Перевірка системи (smoke)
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
            <p>Українська · SoftForTorg v5.7 (хвиля 53)</p>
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
              {roleTemplates.length > 0 && (
                <select
                  data-testid="user-role-template"
                  value={userTemplate}
                  onChange={(e) => {
                    const code = e.target.value
                    setUserTemplate(code)
                    const t = roleTemplates.find((x) => x.code === code)
                    if (t) setNewUser((u) => ({ ...u, roleCode: t.roleCode }))
                  }}
                >
                  <option value="">Шаблон ролі (опційно)</option>
                  {roleTemplates.map((t) => (
                    <option key={t.code} value={t.code}>
                      {t.name}
                    </option>
                  ))}
                </select>
              )}
            </div>
            <button className="btn btn-success" type="submit" style={{ marginTop: '0.75rem' }}>
              Створити
            </button>
          </form>
          <div className="card" style={{ padding: 0 }}>
            <table data-testid="users-table">
              <thead>
                <tr>
                  <th>Логін</th>
                  <th>Імʼя</th>
                  <th>Роль</th>
                  <th>Останній вхід</th>
                  <th>Активний</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {users.map((u) => (
                  <tr key={u.id}>
                    <td>{u.login}</td>
                    <td>{u.displayName}</td>
                    <td>{u.roleName}</td>
                    <td className="muted" style={{ fontSize: '0.85rem' }}>
                      {u.lastLoginAt ? new Date(u.lastLoginAt).toLocaleString('uk-UA') : '—'}
                    </td>
                    <td>{u.isActive ? 'так' : 'ні'}</td>
                    <td>
                      <button
                        type="button"
                        className="btn btn-ghost"
                        data-testid="user-revoke-sessions"
                        onClick={async () => {
                          try {
                            await api(`/api/users/${u.id}/revoke-sessions`, { method: 'POST' })
                            toast.success(`Сесії ${u.login} завершено`)
                            setUsers(await api('/api/users'))
                          } catch (e) {
                            toast.error(e instanceof Error ? e.message : 'Помилка')
                          }
                        }}
                      >
                        Завершити сесії
                      </button>
                    </td>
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
              type="password"
              autoComplete="off"
              value={prro.licenseKey === '********' ? '' : prro.licenseKey || ''}
              onChange={(e) => setPrro({ ...prro, licenseKey: e.target.value })}
              placeholder={prro.hasLicenseKey ? 'Ключ збережено (введіть новий щоб змінити)' : 'License key (Checkbox)'}
            />
            <input
              value={prro.cashierLogin || ''}
              onChange={(e) => setPrro({ ...prro, cashierLogin: e.target.value })}
              placeholder="Логін касира Checkbox"
            />
            <input
              type="password"
              autoComplete="new-password"
              value={prro.cashierPin === '********' ? '' : prro.cashierPin || ''}
              onChange={(e) => setPrro({ ...prro, cashierPin: e.target.value })}
              placeholder={prro.hasCashierPin ? 'PIN збережено (введіть новий щоб змінити)' : 'PIN / пароль касира'}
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
                const payload = {
                  ...prro,
                  // empty = keep existing secret on server
                  licenseKey: prro.licenseKey && prro.licenseKey !== '********' ? prro.licenseKey : '',
                  cashierPin: prro.cashierPin && prro.cashierPin !== '********' ? prro.cashierPin : '',
                }
                setPrro(await api('/api/prro/settings', { method: 'PUT', body: JSON.stringify(payload) }))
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
              type="password"
              autoComplete="off"
              placeholder={
                integrations.hasNovaPoshtaApiKey
                  ? 'НП key збережено (введіть новий щоб змінити)'
                  : 'Nova Poshta API key'
              }
              value={
                integrations.novaPoshtaApiKey === '********' ? '' : integrations.novaPoshtaApiKey || ''
              }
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
              type="password"
              autoComplete="off"
              placeholder={
                integrations.hasUkrPoshtaToken
                  ? 'Укрпошта token збережено'
                  : 'Укрпошта token'
              }
              value={integrations.ukrPoshtaToken === '********' ? '' : integrations.ukrPoshtaToken || ''}
              onChange={(e) => setIntegrations({ ...integrations, ukrPoshtaToken: e.target.value })}
            />
            <input
              type="password"
              autoComplete="off"
              placeholder={integrations.hasSmsApiKey ? 'SMS key збережено' : 'SMS API key'}
              value={integrations.smsApiKey === '********' ? '' : integrations.smsApiKey || ''}
              onChange={(e) => setIntegrations({ ...integrations, smsApiKey: e.target.value })}
            />
            <input
              placeholder="Email from"
              value={integrations.emailFrom || ''}
              onChange={(e) => setIntegrations({ ...integrations, emailFrom: e.target.value })}
            />
            <input
              type="password"
              autoComplete="off"
              placeholder={integrations.hasPrivatToken ? 'Приват token збережено' : 'Приват24 token'}
              value={integrations.privatToken === '********' ? '' : integrations.privatToken || ''}
              onChange={(e) => setIntegrations({ ...integrations, privatToken: e.target.value })}
            />
            <input
              type="password"
              autoComplete="off"
              placeholder={integrations.hasMonobankToken ? 'Mono token збережено' : 'Monobank token'}
              value={integrations.monobankToken === '********' ? '' : integrations.monobankToken || ''}
              onChange={(e) => setIntegrations({ ...integrations, monobankToken: e.target.value })}
            />
          </div>
          <button
            className="btn btn-primary"
            type="button"
            style={{ marginTop: 12 }}
            onClick={async () => {
              const payload = {
                ...integrations,
                novaPoshtaApiKey:
                  integrations.novaPoshtaApiKey && integrations.novaPoshtaApiKey !== '********'
                    ? integrations.novaPoshtaApiKey
                    : '',
                ukrPoshtaToken:
                  integrations.ukrPoshtaToken && integrations.ukrPoshtaToken !== '********'
                    ? integrations.ukrPoshtaToken
                    : '',
                smsApiKey:
                  integrations.smsApiKey && integrations.smsApiKey !== '********'
                    ? integrations.smsApiKey
                    : '',
                privatToken:
                  integrations.privatToken && integrations.privatToken !== '********'
                    ? integrations.privatToken
                    : '',
                monobankToken:
                  integrations.monobankToken && integrations.monobankToken !== '********'
                    ? integrations.monobankToken
                    : '',
              }
              setIntegrations(
                await api('/api/integrations/settings', {
                  method: 'PUT',
                  body: JSON.stringify(payload),
                }),
              )
              setMsg('Інтеграції збережено (секрети зашифровано)')
              toast.success('Інтеграції збережено')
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
