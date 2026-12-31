import { create } from 'zustand'
import { api, setToken, getToken, type User } from '../api/client'

const MUST_CHANGE_KEY = 'sft_must_change_pwd'
const ONBOARD_SKIP_KEY = 'sft_onboard_done'

export class TwoFactorRequiredError extends Error {
  constructor() {
    super('Потрібен код 2FA')
    this.name = 'TwoFactorRequiredError'
  }
}

type AuthState = {
  user: User | null
  loading: boolean
  mustChangePassword: boolean
  login: (login: string, password: string, totpCode?: string) => Promise<void>
  logout: () => void
  loadMe: () => Promise<void>
  clearMustChangePassword: () => void
  hasPermission: (need?: string | string[]) => boolean
}

function readMustChange() {
  return localStorage.getItem(MUST_CHANGE_KEY) === '1'
}

export function canAccess(perms: string[] | undefined, need?: string | string[], roleCode?: string) {
  if (!need) return true
  if (roleCode === 'owner' || roleCode === 'admin') return true
  if (!perms || perms.length === 0) return false
  const needList = Array.isArray(need) ? need : [need]
  return needList.some((p) => perms.includes(p))
}

let loadMePromise: Promise<void> | null = null

export const useAuth = create<AuthState>((set, get) => ({
  user: null,
  loading: true,
  mustChangePassword: readMustChange(),
  async login(login, password, totpCode) {
    const res = await api<{
      token?: string | null
      user?: User | null
      mustChangePassword?: boolean
      requiresTwoFactor?: boolean
    }>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ login, password, totpCode: totpCode || null }),
      skipAuthRedirect: true,
    })
    if (res.requiresTwoFactor) {
      throw new TwoFactorRequiredError()
    }
    if (!res.token || !res.user) {
      throw new Error('Невірна відповідь сервера')
    }
    setToken(res.token)
    const must = !!(res.mustChangePassword || res.user.mustChangePassword)
    if (must) localStorage.setItem(MUST_CHANGE_KEY, '1')
    else localStorage.removeItem(MUST_CHANGE_KEY)
    set({ user: res.user, loading: false, mustChangePassword: must })
  },
  logout() {
    setToken(null)
    localStorage.removeItem(MUST_CHANGE_KEY)
    set({ user: null, loading: false, mustChangePassword: false })
  },
  clearMustChangePassword() {
    localStorage.removeItem(MUST_CHANGE_KEY)
    set({ mustChangePassword: false })
  },
  hasPermission(need) {
    const { user } = get()
    return canAccess(user?.permissions, need, user?.roleCode)
  },
  loadMe() {
    if (get().user && !get().loading) return Promise.resolve()
    if (!getToken()) {
      set({ user: null, loading: false, mustChangePassword: false })
      return Promise.resolve()
    }
    if (loadMePromise) return loadMePromise
    loadMePromise = (async () => {
      try {
        const user = await api<User>('/api/auth/me')
        const must = !!(user.mustChangePassword || readMustChange())
        if (user.mustChangePassword) localStorage.setItem(MUST_CHANGE_KEY, '1')
        set({ user, loading: false, mustChangePassword: must })
      } catch {
        setToken(null)
        localStorage.removeItem(MUST_CHANGE_KEY)
        set({ user: null, loading: false, mustChangePassword: false })
      } finally {
        loadMePromise = null
      }
    })()
    return loadMePromise
  },
}))

if (typeof window !== 'undefined' && getToken()) {
  void useAuth.getState().loadMe()
}

export function markOnboardingDoneLocal() {
  localStorage.setItem(ONBOARD_SKIP_KEY, '1')
}

export function isOnboardingMarkedLocal() {
  return localStorage.getItem(ONBOARD_SKIP_KEY) === '1'
}
