/** Wave 26: shared attention / inbox items */

export type AttentionTone = 'warning' | 'danger' | 'default' | 'info'

export type AttentionItem = {
  id: string
  title: string
  body: string
  to: string
  tone: AttentionTone
  source: 'dashboard' | 'offline' | 'notif' | 'system'
}

const DISMISS_KEY = 'sft_attention_dismissed'

export function loadDismissed(): Set<string> {
  try {
    const day = new Date().toISOString().slice(0, 10)
    const raw = JSON.parse(localStorage.getItem(DISMISS_KEY) || '{}') as {
      day?: string
      ids?: string[]
    }
    if (raw.day !== day) return new Set()
    return new Set(raw.ids || [])
  } catch {
    return new Set()
  }
}

export function dismissAttention(id: string) {
  const day = new Date().toISOString().slice(0, 10)
  const set = loadDismissed()
  set.add(id)
  localStorage.setItem(DISMISS_KEY, JSON.stringify({ day, ids: [...set] }))
}

export function clearAttentionDismissed() {
  localStorage.removeItem(DISMISS_KEY)
}

export function buildAttentionFromDash(dash: {
  openShifts?: number
  lowStockCount?: number
  unreadNotifications?: number
  draftDocuments?: number
  failedFiscal?: number
} | null): AttentionItem[] {
  const items: AttentionItem[] = []
  if ((dash?.openShifts ?? 0) > 0) {
    items.push({
      id: 'shifts',
      title: `${dash!.openShifts} відкрит(их) змін`,
      body: 'Перевірте касу та закрийте зміну після дня',
      to: '/pos',
      tone: 'warning',
      source: 'dashboard',
    })
  }
  if ((dash?.lowStockCount ?? 0) > 0) {
    items.push({
      id: 'low',
      title: `${dash!.lowStockCount} товарів з низьким залишком`,
      body: 'Сформуйте замовлення або зробіть прихід',
      to: '/warehouse?low=1',
      tone: 'warning',
      source: 'dashboard',
    })
  }
  if ((dash?.draftDocuments ?? 0) > 0) {
    items.push({
      id: 'drafts',
      title: `${dash!.draftDocuments} чернеток документів`,
      body: 'Проведіть або скасуйте незавершені документи',
      to: '/documents?status=0',
      tone: 'info',
      source: 'dashboard',
    })
  }
  if ((dash?.failedFiscal ?? 0) > 0) {
    items.push({
      id: 'fiscal-fail',
      title: `${dash!.failedFiscal} чеків з помилкою фіскалізації`,
      body: 'Перевірте пРРО / Checkbox у Налаштуваннях',
      to: '/settings',
      tone: 'danger',
      source: 'system',
    })
  }
  if ((dash?.unreadNotifications ?? 0) > 0) {
    items.push({
      id: 'notif',
      title: `${dash!.unreadNotifications} непрочитаних сповіщень`,
      body: 'Агент, зміни, склад',
      to: '/inbox',
      tone: 'default',
      source: 'notif',
    })
  }
  try {
    const q = JSON.parse(localStorage.getItem('sft_pos_offline_queue') || '[]') as unknown[]
    if (q.length > 0) {
      items.push({
        id: 'offline-pos',
        title: `Офлайн-каса: ${q.length}`,
        body: 'Продажі чекають синхронізації',
        to: '/pos',
        tone: 'danger',
        source: 'offline',
      })
    }
  } catch {
    /* ignore */
  }
  try {
    const inv = JSON.parse(localStorage.getItem('sft_inv_queue') || '[]') as unknown[]
    if (inv.length > 0) {
      items.push({
        id: 'offline-inv',
        title: `Офлайн-інвент: ${inv.length}`,
        body: 'Черга мобільної інвентаризації',
        to: '/mobile/inventory',
        tone: 'danger',
        source: 'offline',
      })
    }
  } catch {
    /* ignore */
  }
  return items
}
