import { useEffect, useState } from 'react'
import { useAuth } from '../store/auth'
import './SoftLock.css'

const PIN_KEY = 'sft_station_pin'
const LOCKED_KEY = 'sft_soft_locked'

function hashPin(pin: string) {
  // lightweight non-crypto hash for station PIN (not password security)
  let h = 0
  for (let i = 0; i < pin.length; i++) h = (Math.imul(31, h) + pin.charCodeAt(i)) | 0
  return `p${h}`
}

export function getStationPinSet() {
  return !!localStorage.getItem(PIN_KEY)
}

export function setStationPin(pin: string) {
  if (pin.length < 4) throw new Error('PIN мінімум 4 цифри')
  localStorage.setItem(PIN_KEY, hashPin(pin))
}

export function clearStationPin() {
  localStorage.removeItem(PIN_KEY)
  localStorage.removeItem(LOCKED_KEY)
}

export function SoftLockHost() {
  const user = useAuth((s) => s.user)
  const [locked, setLocked] = useState(() => localStorage.getItem(LOCKED_KEY) === '1')
  const [pin, setPin] = useState('')
  const [err, setErr] = useState('')

  useEffect(() => {
    const onLock = () => {
      if (!getStationPinSet()) return
      localStorage.setItem(LOCKED_KEY, '1')
      setLocked(true)
      setPin('')
      setErr('')
    }
    window.addEventListener('sft-soft-lock', onLock)
    return () => window.removeEventListener('sft-soft-lock', onLock)
  }, [])

  if (!user || !locked || !getStationPinSet()) return null

  function unlock(e: React.FormEvent) {
    e.preventDefault()
    const stored = localStorage.getItem(PIN_KEY)
    if (stored && hashPin(pin) === stored) {
      localStorage.removeItem(LOCKED_KEY)
      setLocked(false)
      setPin('')
      setErr('')
    } else {
      setErr('Невірний PIN')
      setPin('')
    }
  }

  return (
    <div className="soft-lock-overlay" data-testid="soft-lock" role="dialog" aria-modal="true">
      <form className="soft-lock-card card" onSubmit={unlock}>
        <h2 className="page-title" style={{ fontSize: '1.2rem' }}>
          Каса заблокована
        </h2>
        <p className="muted">
          {user.displayName} · введіть PIN станції
        </p>
        {err && (
          <div className="error-box" role="alert">
            {err}
          </div>
        )}
        <input
          type="password"
          inputMode="numeric"
          autoFocus
          className="soft-lock-input"
          value={pin}
          onChange={(e) => setPin(e.target.value.replace(/\D/g, '').slice(0, 8))}
          placeholder="••••"
          data-testid="soft-lock-pin"
          autoComplete="off"
        />
        <button className="btn btn-primary btn-lg" type="submit" data-testid="soft-lock-unlock">
          Розблокувати
        </button>
      </form>
    </div>
  )
}

export function requestSoftLock() {
  window.dispatchEvent(new Event('sft-soft-lock'))
}
