import { useState, type FormEvent } from 'react'
import { api, setToken, type User } from '../api/client'
import { useAuth } from '../store/auth'
import { useToast } from '../store/toast'

type Props = {
  open: boolean
  forced?: boolean
  onClose: () => void
}

export function ChangePasswordModal({ open, forced, onClose }: Props) {
  const { clearMustChangePassword } = useAuth()
  const toast = useToast()
  const setUser = useAuth.setState
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  if (!open) return null

  async function submit(e: FormEvent) {
    e.preventDefault()
    setError('')
    if (next.length < 8) {
      setError('Новий пароль — мінімум 8 символів')
      return
    }
    if (next !== confirm) {
      setError('Паролі не збігаються')
      return
    }
    setBusy(true)
    try {
      const res = await api<{ token: string; user: User; mustChangePassword?: boolean }>(
        '/api/auth/change-password',
        {
          method: 'POST',
          body: JSON.stringify({ currentPassword: current, newPassword: next }),
        },
      )
      setToken(res.token)
      setUser({ user: res.user, mustChangePassword: false })
      clearMustChangePassword()
      toast.success('Пароль змінено')
      setCurrent('')
      setNext('')
      setConfirm('')
      onClose()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="modal-backdrop" role="dialog" aria-modal="true" aria-labelledby="pwd-title">
      <form className="modal-card card" onSubmit={submit}>
        <h2 id="pwd-title" className="page-title" style={{ fontSize: '1.15rem' }}>
          {forced ? 'Змініть пароль' : 'Зміна пароля'}
        </h2>
        {forced && (
          <p className="page-sub" style={{ marginBottom: '0.75rem' }}>
            Демо-пароль небезпечний. Вкажіть новий пароль (мін. 8 символів), щоб продовжити.
          </p>
        )}
        {error && (
          <div className="error-box" role="alert">
            {error}
          </div>
        )}
        <label className="field">
          <span>Поточний пароль</span>
          <input
            type="password"
            autoComplete="current-password"
            value={current}
            onChange={(e) => setCurrent(e.target.value)}
            required
            autoFocus
          />
        </label>
        <label className="field">
          <span>Новий пароль</span>
          <input
            type="password"
            autoComplete="new-password"
            value={next}
            onChange={(e) => setNext(e.target.value)}
            required
            minLength={8}
          />
        </label>
        <label className="field">
          <span>Підтвердження</span>
          <input
            type="password"
            autoComplete="new-password"
            value={confirm}
            onChange={(e) => setConfirm(e.target.value)}
            required
            minLength={8}
          />
        </label>
        <div className="toolbar" style={{ marginTop: '0.75rem', marginBottom: 0 }}>
          {!forced && (
            <button type="button" className="btn btn-ghost" onClick={onClose} disabled={busy}>
              Скасувати
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={busy} style={{ marginLeft: 'auto' }}>
            {busy ? 'Збереження…' : 'Зберегти пароль'}
          </button>
        </div>
      </form>
    </div>
  )
}
