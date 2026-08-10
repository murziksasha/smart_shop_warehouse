/** Wave 26: saved list views (products / warehouse) */

export type SavedView = {
  id: string
  label: string
  q?: string
  kindFilter?: string
  onlyLow?: boolean
  warehouseId?: string
}

const KEY = (scope: string) => `sft_views_${scope}`

export function loadViews(scope: string): SavedView[] {
  try {
    return JSON.parse(localStorage.getItem(KEY(scope)) || '[]') as SavedView[]
  } catch {
    return []
  }
}

export function saveView(scope: string, view: Omit<SavedView, 'id'>) {
  const list = loadViews(scope)
  const id = `v-${Date.now()}`
  const next = [{ ...view, id }, ...list].slice(0, 12)
  localStorage.setItem(KEY(scope), JSON.stringify(next))
  return next
}

export function removeView(scope: string, id: string) {
  const next = loadViews(scope).filter((v) => v.id !== id)
  localStorage.setItem(KEY(scope), JSON.stringify(next))
  return next
}
