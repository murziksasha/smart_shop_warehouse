/** Wave 28–30: privacy-first local telemetry + optional server flush. */

export type TelemetryEvent = {
  t: number
  name: string
  path?: string
  ms?: number
  meta?: Record<string, string | number | boolean | undefined>
}

const KEY = 'sft_metrics'
const OPT_KEY = 'sft_telemetry_off'
const SERVER_KEY = 'sft_telemetry_server'
const MAX = 500

export function isTelemetryEnabled() {
  return localStorage.getItem(OPT_KEY) !== '1'
}

export function setTelemetryEnabled(on: boolean) {
  if (on) localStorage.removeItem(OPT_KEY)
  else localStorage.setItem(OPT_KEY, '1')
}

export function isServerTelemetryEnabled() {
  return localStorage.getItem(SERVER_KEY) === '1'
}

export function setServerTelemetryEnabled(on: boolean) {
  if (on) localStorage.setItem(SERVER_KEY, '1')
  else localStorage.removeItem(SERVER_KEY)
}

export function track(
  name: string,
  meta?: Record<string, string | number | boolean | undefined>,
  ms?: number,
) {
  if (!isTelemetryEnabled()) return
  try {
    const raw = localStorage.getItem(KEY)
    const list: TelemetryEvent[] = raw ? (JSON.parse(raw) as TelemetryEvent[]) : []
    list.push({
      t: Date.now(),
      name,
      path: typeof location !== 'undefined' ? location.pathname : undefined,
      ms,
      meta,
    })
    while (list.length > MAX) list.shift()
    localStorage.setItem(KEY, JSON.stringify(list))
  } catch {
    /* quota */
  }
}

export function getTelemetryEvents(): TelemetryEvent[] {
  try {
    return JSON.parse(localStorage.getItem(KEY) || '[]') as TelemetryEvent[]
  } catch {
    return []
  }
}

export function clearTelemetry() {
  localStorage.removeItem(KEY)
}

export function telemetrySummary() {
  const events = getTelemetryEvents()
  const counts: Record<string, number> = {}
  for (const e of events) {
    counts[e.name] = (counts[e.name] || 0) + 1
  }
  const top = Object.entries(counts)
    .sort((a, b) => b[1] - a[1])
    .slice(0, 20)
  const payOpen = counts['pos.pay_drawer_open'] || 0
  const payOk = counts['pos.pay_success'] || 0
  const payErr = counts['pos.pay_error'] || 0
  return {
    total: events.length,
    top,
    funnel: { payOpen, payOk, payErr },
    since: events[0]?.t,
    last: events[events.length - 1]?.t,
  }
}

/** Wave 30: POST batch to API; keeps local buffer. */
export async function flushTelemetryToServer(): Promise<{ accepted: number } | null> {
  if (!isTelemetryEnabled() || !isServerTelemetryEnabled()) return null
  const events = getTelemetryEvents().slice(-100)
  if (!events.length) return { accepted: 0 }
  try {
    const { api } = await import('../api/client')
    const station = localStorage.getItem('sft_station_code') || undefined
    const res = await api<{ accepted: number }>('/api/telemetry/events', {
      method: 'POST',
      body: JSON.stringify({
        stationCode: station,
        events: events.map((e) => ({
          t: e.t,
          name: e.name,
          path: e.path,
          ms: e.ms,
          meta: e.meta,
        })),
      }),
    })
    return res
  } catch {
    return null
  }
}

let flushTimer: number | undefined
export function scheduleTelemetryFlush() {
  if (typeof window === 'undefined') return
  if (flushTimer) return
  flushTimer = window.setInterval(() => {
    void flushTelemetryToServer()
  }, 60_000)
  window.addEventListener('online', () => void flushTelemetryToServer())
}
