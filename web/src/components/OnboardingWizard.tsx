import { useEffect, useState, type FormEvent } from 'react'
import { api, setToken, type User } from '../api/client'
import { useAuth } from '../store/auth'
import { useToast } from '../store/toast'

type Status = {
  completed: boolean
  companyName: string
  legalName?: string
  taxId?: string
  defaultWarehouseName: string
  defaultCenterName: string
  mustChangePassword: boolean
}

type Props = {
  onDone: () => void
}

export function OnboardingWizard({ onDone }: Props) {
  const toast = useToast()
  const { clearMustChangePassword } = useAuth()
  const [step, setStep] = useState(0)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [companyName, setCompanyName] = useState('')
  const [legalName, setLegalName] = useState('')
  const [taxId, setTaxId] = useState('')
  const [storeName, setStoreName] = useState('')
  const [warehouseName, setWarehouseName] = useState('')
  const [currentPwd, setCurrentPwd] = useState('')
  const [newPwd, setNewPwd] = useState('')
  const [confirmPwd, setConfirmPwd] = useState('')

  useEffect(() => {
    api<Status>('/api/onboarding/status')
      .then((s) => {
        if (s.completed) {
          onDone()
          return
        }
        setCompanyName(s.companyName || '')
        setLegalName(s.legalName || '')
        setTaxId(s.taxId || '')
        setStoreName(s.defaultCenterName || '')
        setWarehouseName(s.defaultWarehouseName || '')
        setLoading(false)
      })
      .catch(() => {
        onDone()
      })
  }, [onDone])

  if (loading) {
    return (
      <div className="onboard-overlay">
        <div className="skeleton" style={{ width: 360, height: 220 }} />
      </div>
    )
  }

  async function finish(e: FormEvent) {
    e.preventDefault()
    setError('')
    if (!companyName.trim()) {
      setError('Вкажіть назву компанії')
      return
    }
    if (newPwd) {
      if (newPwd.length < 8) {
        setError('Пароль — мінімум 8 символів')
        return
      }
      if (newPwd !== confirmPwd) {
        setError('Паролі не збігаються')
        return
      }
      if (!currentPwd) {
        setError('Вкажіть поточний пароль')
        return
      }
    }
    setBusy(true)
    try {
      const res = await api<{
        completed: boolean
        token?: string
        user?: User
        mustChangePassword?: boolean
      }>('/api/onboarding/complete', {
        method: 'POST',
        body: JSON.stringify({
          companyName: companyName.trim(),
          legalName: legalName.trim() || null,
          taxId: taxId.trim() || null,
          storeName: storeName.trim() || null,
          warehouseName: warehouseName.trim() || null,
          newPassword: newPwd || null,
          currentPassword: currentPwd || null,
        }),
      })
      if (res.token && res.user) {
        setToken(res.token)
        useAuth.setState({ user: res.user, mustChangePassword: !!res.mustChangePassword })
        if (!res.mustChangePassword) clearMustChangePassword()
      }
      toast.success('Налаштування збережено', 'Можна починати роботу')
      onDone()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="onboard-overlay">
      <form className="onboard-card card" onSubmit={finish}>
        <div className="onboard-steps">
          {['Компанія', 'Точка', 'Пароль'].map((label, i) => (
            <button
              key={label}
              type="button"
              className={`onboard-step${step === i ? ' active' : ''}${step > i ? ' done' : ''}`}
              onClick={() => setStep(i)}
            >
              {i + 1}. {label}
            </button>
          ))}
        </div>

        <h1 className="page-title">Перший запуск</h1>
        <p className="page-sub">Налаштуйте магазин за 1 хвилину</p>

        {error && (
          <div className="error-box" role="alert">
            {error}
          </div>
        )}

        {step === 0 && (
          <div className="onboard-body">
            <label className="field">
              <span>Назва компанії *</span>
              <input value={companyName} onChange={(e) => setCompanyName(e.target.value)} autoFocus />
            </label>
            <label className="field">
              <span>Юридична назва</span>
              <input value={legalName} onChange={(e) => setLegalName(e.target.value)} />
            </label>
            <label className="field">
              <span>ЄДРПОУ / ІПН</span>
              <input value={taxId} onChange={(e) => setTaxId(e.target.value)} />
            </label>
          </div>
        )}

        {step === 1 && (
          <div className="onboard-body">
            <label className="field">
              <span>Назва магазину / ТЦ</span>
              <input value={storeName} onChange={(e) => setStoreName(e.target.value)} autoFocus />
            </label>
            <label className="field">
              <span>Основний склад</span>
              <input value={warehouseName} onChange={(e) => setWarehouseName(e.target.value)} />
            </label>
          </div>
        )}

        {step === 2 && (
          <div className="onboard-body">
            <p className="muted" style={{ marginTop: 0 }}>
              Рекомендуємо змінити демо-пароль зараз (мін. 8 символів). Можна пропустити.
            </p>
            <label className="field">
              <span>Поточний пароль</span>
              <input
                type="password"
                value={currentPwd}
                onChange={(e) => setCurrentPwd(e.target.value)}
                autoComplete="current-password"
              />
            </label>
            <label className="field">
              <span>Новий пароль</span>
              <input
                type="password"
                value={newPwd}
                onChange={(e) => setNewPwd(e.target.value)}
                autoComplete="new-password"
              />
            </label>
            <label className="field">
              <span>Підтвердження</span>
              <input
                type="password"
                value={confirmPwd}
                onChange={(e) => setConfirmPwd(e.target.value)}
                autoComplete="new-password"
              />
            </label>
          </div>
        )}

        <div className="toolbar" style={{ marginBottom: 0, marginTop: '1rem' }}>
          {step > 0 && (
            <button type="button" className="btn btn-ghost" onClick={() => setStep((s) => s - 1)} disabled={busy}>
              Назад
            </button>
          )}
          {step < 2 ? (
            <button
              type="button"
              className="btn btn-primary"
              style={{ marginLeft: 'auto' }}
              onClick={() => setStep((s) => s + 1)}
            >
              Далі
            </button>
          ) : (
            <button type="submit" className="btn btn-primary" style={{ marginLeft: 'auto' }} disabled={busy}>
              {busy ? 'Збереження…' : 'Завершити'}
            </button>
          )}
        </div>
      </form>
    </div>
  )
}
