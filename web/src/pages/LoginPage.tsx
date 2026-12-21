import { useState, type FormEvent } from 'react'
import { Navigate, useNavigate, useSearchParams } from 'react-router-dom'
import { ApiError } from '../api/client'
import { TwoFactorRequiredError, useAuth } from '../store/auth'
import { IconEye, IconEyeOff } from '../components/Icons'
import { useBrand } from '../store/brand'
import { api, setToken } from '../api/client'
import { assertionToJson, toRequestOptions, webAuthnSupported } from '../lib/webauthn'
import './LoginPage.css'

const isDev = import.meta.env.DEV

export function LoginPage() {
  const { user, login, loadMe } = useAuth()
  const brand = useBrand()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const [loginName, setLoginName] = useState('')
  const [password, setPassword] = useState('')
  const [totpCode, setTotpCode] = useState('')
  const [need2fa, setNeed2fa] = useState(false)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [showPassword, setShowPassword] = useState(false)

  const hasExplicitNext = Boolean(params.get('next'))
  const nextRaw = params.get('next') || '/'
  const next = nextRaw.startsWith('/') && !nextRaw.startsWith('//') ? nextRaw : '/'
  const effectiveNext = (u?: { roleCode?: string } | null) =>
    !hasExplicitNext && u?.roleCode === 'cashier' ? '/pos' : next

  if (user) return <Navigate to={effectiveNext(user)} replace />

  async function onSubmit(e: FormEvent) {
    e.preventDefault()
    setError('')
    if (!loginName.trim() || !password) {
      setError('Вкажіть логін і пароль')
      return
    }
    if (need2fa && !totpCode.trim()) {
      setError('Введіть код з додатка Authenticator')
      return
    }
    setBusy(true)
    try {
      await login(loginName.trim(), password, need2fa ? totpCode.trim() : undefined)
      const current = useAuth.getState().user
      navigate(effectiveNext(current))
    } catch (err) {
      if (err instanceof TwoFactorRequiredError) {
        setNeed2fa(true)
        setError('')
        setTotpCode('')
      } else if (err instanceof ApiError && err.status === 429) {
        setError(err.message || 'Забагато спроб. Зачекайте кілька хвилин.')
      } else if (err instanceof ApiError && err.status === 0) {
        setError(err.message)
      } else {
        setError(err instanceof Error ? err.message : 'Помилка входу')
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="login-page">
      <form className="login-card" onSubmit={onSubmit} autoComplete="on" data-testid="login-form">
        <div className="login-brand">
          {brand.logoDataUrl ? (
            <img src={brand.logoDataUrl} alt="" className="login-mark-img" />
          ) : (
            <div className="login-mark" aria-hidden>
              {brand.mark || 'ТС'}
            </div>
          )}
          <h1>{brand.name || 'Торг Софт'}</h1>
          <p className="muted">Облік торгівлі · SoftForTorg</p>
        </div>

        {error && (
          <div className="error-box" role="alert">
            {error}
          </div>
        )}

        {!need2fa ? (
          <>
            <label className="field">
              <span>Логін</span>
              <input
                name="username"
                autoComplete="username"
                value={loginName}
                onChange={(e) => setLoginName(e.target.value)}
                autoFocus
                disabled={busy}
                placeholder="Ваш логін"
                data-testid="login-username"
              />
            </label>

            <label className="field">
              <span>Пароль</span>
              <div className="password-row">
                <input
                  name="password"
                  type={showPassword ? 'text' : 'password'}
                  autoComplete="current-password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  disabled={busy}
                  placeholder="••••••••"
                  data-testid="login-password"
                />
                <button
                  type="button"
                  className="btn btn-ghost password-toggle"
                  onClick={() => setShowPassword((v) => !v)}
                  tabIndex={-1}
                  aria-label={showPassword ? 'Приховати пароль' : 'Показати пароль'}
                >
                  {showPassword ? <IconEyeOff size={18} /> : <IconEye size={18} />}
                </button>
              </div>
            </label>
          </>
        ) : (
          <label className="field">
            <span>Код 2FA (Authenticator)</span>
            <input
              name="totp"
              inputMode="numeric"
              autoComplete="one-time-code"
              value={totpCode}
              onChange={(e) => setTotpCode(e.target.value.replace(/[^0-9a-fA-F-]/g, '').slice(0, 12))}
              autoFocus
              disabled={busy}
              placeholder="000000 або xxxx-xxxx"
              data-testid="login-totp"
            />
            <span className="muted" style={{ fontSize: '0.8rem' }}>
              Користувач: {loginName} · або recovery-код (xxxx-xxxx)
            </span>
          </label>
        )}

        <button className="btn btn-primary btn-lg" type="submit" disabled={busy} data-testid="login-submit">
          {busy ? 'Вхід…' : need2fa ? 'Підтвердити 2FA' : 'Увійти'}
        </button>

        {!need2fa && webAuthnSupported() && (
          <button
            type="button"
            className="btn btn-ghost btn-lg"
            data-testid="login-passkey"
            disabled={busy}
            onClick={async () => {
              setError('')
              setBusy(true)
              try {
                const options = await api('/api/webauthn/login/options', {
                  method: 'POST',
                  body: JSON.stringify({ login: loginName.trim() || null }),
                  skipAuthRedirect: true,
                })
                const publicKey = toRequestOptions(options)
                const cred = (await navigator.credentials.get({ publicKey })) as PublicKeyCredential
                if (!cred) throw new Error('Скасовано')
                const res = await api<{ token: string; user: unknown }>('/api/webauthn/login', {
                  method: 'POST',
                  body: JSON.stringify({ assertion: assertionToJson(cred) }),
                  skipAuthRedirect: true,
                })
                setToken(res.token)
                await loadMe()
                navigate(next)
              } catch (e) {
                setError(e instanceof Error ? e.message : 'Passkey помилка')
              } finally {
                setBusy(false)
              }
            }}
          >
            Увійти з Passkey
          </button>
        )}

        {need2fa && (
          <button
            type="button"
            className="btn btn-ghost"
            onClick={() => {
              setNeed2fa(false)
              setTotpCode('')
            }}
          >
            ← Назад
          </button>
        )}

        {isDev && !need2fa && (
          <p className="login-hint muted">
            Dev: <code>admin / admin</code> · <code>cashier / cashier</code>
          </p>
        )}
      </form>
    </div>
  )
}
