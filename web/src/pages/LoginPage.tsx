import { useState, type FormEvent } from 'react'
import { Navigate, useNavigate } from 'react-router-dom'
import { useAuth } from '../store/auth'
import './LoginPage.css'

export function LoginPage() {
  const { user, login } = useAuth()
  const navigate = useNavigate()
  const [loginName, setLoginName] = useState('admin')
  const [password, setPassword] = useState('admin')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  if (user) return <Navigate to="/" replace />

  async function onSubmit(e: FormEvent) {
    e.preventDefault()
    setError('')
    setBusy(true)
    try {
      await login(loginName, password)
      navigate('/')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка входу')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="login-page">
      <form className="login-card" onSubmit={onSubmit}>
        <div className="login-brand">
          <div className="login-mark">ТС</div>
          <h1>Торг Софт</h1>
          <p className="muted">Облік торгівлі · SoftForTorg</p>
        </div>
        {error && <div className="error-box">{error}</div>}
        <label className="field">
          <span>Логін</span>
          <input value={loginName} onChange={(e) => setLoginName(e.target.value)} autoFocus />
        </label>
        <label className="field">
          <span>Пароль</span>
          <input type="password" value={password} onChange={(e) => setPassword(e.target.value)} />
        </label>
        <button className="btn btn-primary btn-lg" type="submit" disabled={busy}>
          {busy ? 'Вхід…' : 'Увійти'}
        </button>
        <p className="login-hint muted">
          Демо: <code>admin / admin</code> або <code>cashier / cashier</code>
        </p>
      </form>
    </div>
  )
}
