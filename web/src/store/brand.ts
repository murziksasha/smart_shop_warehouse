import { create } from 'zustand'
import { api } from '../api/client'

const KEY = 'sft_brand'

export type BrandSettings = {
  name: string
  mark: string
  accent: string
  logoDataUrl?: string
}

const defaults: BrandSettings = {
  name: 'Торг Софт',
  mark: 'ТС',
  accent: '',
}

function loadLocal(): BrandSettings {
  try {
    const raw = localStorage.getItem(KEY)
    if (!raw) return { ...defaults }
    return { ...defaults, ...JSON.parse(raw) }
  } catch {
    return { ...defaults }
  }
}

function applyDom(b: BrandSettings) {
  const root = document.documentElement
  if (b.accent) {
    root.style.setProperty('--brand-accent', b.accent)
    root.dataset.brandAccent = '1'
  } else {
    root.style.removeProperty('--brand-accent')
    delete root.dataset.brandAccent
  }
}

function persistLocal(settings: BrandSettings) {
  localStorage.setItem(KEY, JSON.stringify(settings))
  applyDom(settings)
}

type BrandState = BrandSettings & {
  hydrated: boolean
  setBrand: (partial: Partial<BrandSettings>) => void
  resetBrand: () => void
  hydrate: () => void
  /** Wave 24: load from server (falls back to local) */
  hydrateFromServer: () => Promise<void>
  /** Wave 24: save to server + local */
  saveToServer: () => Promise<void>
}

export const useBrand = create<BrandState>((set, get) => ({
  ...loadLocal(),
  hydrated: false,
  hydrate: () => {
    const b = loadLocal()
    set({ ...b, hydrated: true })
    applyDom(b)
  },
  hydrateFromServer: async () => {
    try {
      const s = await api<BrandSettings>('/api/company/brand')
      const next: BrandSettings = {
        name: s.name || defaults.name,
        mark: s.mark || defaults.mark,
        accent: s.accent || '',
        logoDataUrl: s.logoDataUrl || undefined,
      }
      persistLocal(next)
      set({ ...next, hydrated: true })
    } catch {
      get().hydrate()
    }
  },
  setBrand: (partial) => {
    const cur = get()
    const next: BrandSettings = {
      name: partial.name ?? cur.name,
      mark: partial.mark ?? cur.mark,
      accent: partial.accent ?? cur.accent,
      logoDataUrl: partial.logoDataUrl !== undefined ? partial.logoDataUrl : cur.logoDataUrl,
    }
    persistLocal(next)
    set(next)
  },
  saveToServer: async () => {
    const { name, mark, accent, logoDataUrl } = get()
    const s = await api<BrandSettings>('/api/company/brand', {
      method: 'PUT',
      body: JSON.stringify({ name, mark, accent, logoDataUrl: logoDataUrl ?? '' }),
    })
    const next: BrandSettings = {
      name: s.name,
      mark: s.mark,
      accent: s.accent || '',
      logoDataUrl: s.logoDataUrl || undefined,
    }
    persistLocal(next)
    set(next)
  },
  resetBrand: () => {
    localStorage.removeItem(KEY)
    applyDom(defaults)
    set({ ...defaults })
    void api('/api/company/brand', {
      method: 'PUT',
      body: JSON.stringify({
        name: defaults.name,
        mark: defaults.mark,
        accent: '',
        logoDataUrl: '',
      }),
    }).catch(() => {})
  },
}))
