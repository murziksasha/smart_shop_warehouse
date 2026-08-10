import { useEffect, useRef, useState } from 'react'

/**
 * Warns after `warnMs` of inactivity; fires onTimeout after `timeoutMs`.
 * Default: warn at 11h, timeout at 12h (aligned with JWT ExpireHours).
 */
export function useIdleTimeout(opts?: {
  warnMs?: number
  timeoutMs?: number
  enabled?: boolean
  onTimeout?: () => void
}) {
  const warnMs = opts?.warnMs ?? 11 * 60 * 60 * 1000
  const timeoutMs = opts?.timeoutMs ?? 12 * 60 * 60 * 1000
  const enabled = opts?.enabled ?? true
  const onTimeout = opts?.onTimeout
  const [warning, setWarning] = useState(false)
  const lastRef = useRef(Date.now())

  useEffect(() => {
    if (!enabled) return
    const bump = () => {
      lastRef.current = Date.now()
      setWarning(false)
    }
    const events = ['mousemove', 'keydown', 'click', 'touchstart', 'scroll'] as const
    events.forEach((e) => window.addEventListener(e, bump, { passive: true }))
    const t = window.setInterval(() => {
      const idle = Date.now() - lastRef.current
      if (idle >= timeoutMs) {
        onTimeout?.()
      } else if (idle >= warnMs) {
        setWarning(true)
      }
    }, 30_000)
    return () => {
      events.forEach((e) => window.removeEventListener(e, bump))
      clearInterval(t)
    }
  }, [enabled, warnMs, timeoutMs, onTimeout])

  return { warning, dismissWarning: () => setWarning(false) }
}
