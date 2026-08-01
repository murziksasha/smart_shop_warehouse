import { create } from 'zustand'
import { api, setToken, getToken, type User } from '../api/client'

type AuthState = {
  user: User | null
  loading: boolean
  login: (login: string, password: string) => Promise<void>
  logout: () => void
  loadMe: () => Promise<void>
}

export const useAuth = create<AuthState>((set) => ({
  user: null,
  loading: true,
  async login(login, password) {
    const res = await api<{ token: string; user: User }>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ login, password }),
    })
    setToken(res.token)
    set({ user: res.user })
  },
  logout() {
    setToken(null)
    set({ user: null })
  },
  async loadMe() {
    if (!getToken()) {
      set({ user: null, loading: false })
      return
    }
    try {
      const user = await api<User>('/api/auth/me')
      set({ user, loading: false })
    } catch {
      setToken(null)
      set({ user: null, loading: false })
    }
  },
}))
