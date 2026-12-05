import { useCallback, useEffect, useMemo, useState, type CSSProperties } from 'react'
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { canAccess, useAuth } from '../store/auth'
import { useToast } from '../store/toast'
import { onSessionEvent } from '../api/client'
import { useOnline } from '../hooks/useOnline'
import { useIdleTimeout } from '../hooks/useIdleTimeout'
import { CommandPalette } from '../pages/Wave4Pages'
import { ChangePasswordModal } from './ChangePasswordModal'
import { OnboardingWizard } from './OnboardingWizard'
import { ShortcutsHelp } from './ShortcutsHelp'
import { ErrorBoundary } from './ErrorBoundary'
import { CoachMarks } from './CoachMarks'
import { MobileBottomNav } from './MobileBottomNav'
import {
  IconBell,
  IconCash,
  IconChart,
  IconDoc,
  IconHome,
  IconMenu,
  IconMoon,
  IconPanelLeft,
  IconSearch,
  IconSettings,
  IconStar,
  IconSun,
  IconWarehouse,
  IconX,
} from './Icons'
import { useBrand } from '../store/brand'
import { setRealtimeHandlers, startRealtime, stopRealtime } from '../realtime/hub'
import './AppLayout.css'

type NavItem = { to: string; label: string; end?: boolean; perm?: string | string[]; roles?: string[] }
type WorkspaceId = 'pos' | 'stock' | 'office' | 'system' | 'all'

const WORKSPACES: { id: WorkspaceId; label: string }[] = [
  { id: 'pos', label: 'Каса' },
  { id: 'stock', label: 'Склад' },
  { id: 'office', label: 'Офіс' },
  { id: 'system', label: 'Система' },
  { id: 'all', label: 'Усе' },
]

const navGroups: { title: string; workspace: WorkspaceId | WorkspaceId[]; items: NavItem[]; roles?: string[] }[] = [
  {
    title: 'Каса',
    workspace: 'pos',
    roles: ['cashier'],
    items: [
      { to: '/pos', label: 'Каса (POS)', perm: 'pos.use' },
      { to: '/returns', label: 'Повернення', perm: 'pos.use' },
      { to: '/products', label: 'Товари (пошук)', perm: 'products.view' },
    ],
  },
  {
    title: 'Основне',
    workspace: ['office', 'pos'],
    roles: ['owner', 'admin', 'merchandiser', 'viewer'],
    items: [
      { to: '/', label: 'Огляд', end: true, roles: ['owner', 'admin', 'merchandiser', 'viewer'] },
      { to: '/pos', label: 'Каса (POS)', perm: 'pos.use' },
      { to: '/products', label: 'Товари', perm: 'products.view' },
      { to: '/documents', label: 'Документи', perm: 'documents.view' },
      { to: '/warehouse', label: 'Склад', perm: 'warehouse.view' },
      { to: '/reports', label: 'Звіти', perm: 'reports.view', roles: ['owner', 'admin', 'viewer'] },
      { to: '/reports-ext', label: 'Звіти+', perm: 'reports.view', roles: ['owner', 'admin'] },
      { to: '/finance', label: 'Фінанси', perm: 'finance.view', roles: ['owner', 'admin'] },
    ],
  },
  {
    title: 'Складські операції',
    workspace: 'stock',
    roles: ['owner', 'admin', 'merchandiser'],
    items: [
      { to: '/receipts', label: 'Прихід', perm: 'documents.post' },
      { to: '/transfers', label: 'Переміщення', perm: 'documents.post' },
      { to: '/writeoffs', label: 'Списання', perm: 'documents.post' },
      { to: '/inventory', label: 'Інвентаризація', perm: 'documents.post' },
      { to: '/revaluation', label: 'Переоцінка', perm: 'documents.post' },
      { to: '/stock-limits', label: 'Мін. залишки', perm: 'warehouse.view' },
      { to: '/mobile/inventory', label: 'Моб. інвент.', perm: 'documents.post' },
      { to: '/supplier-orders', label: 'Зам. постачальнику', perm: 'documents.post' },
      { to: '/store-orders', label: 'Замовлення точки', perm: 'documents.post', roles: ['owner', 'admin'] },
      { to: '/invoices', label: 'Рахунки', perm: 'documents.post', roles: ['owner', 'admin'] },
      { to: '/assembly', label: 'Комплектація', perm: 'documents.post', roles: ['owner', 'admin', 'merchandiser'] },
      { to: '/returns', label: 'Повернення', perm: 'pos.use', roles: ['owner', 'admin'] },
    ],
  },
  {
    title: 'Мережа / CRM',
    workspace: 'office',
    roles: ['owner', 'admin', 'merchandiser'],
    items: [
      { to: '/network', label: 'Мережа', perm: 'network.manage' },
      { to: '/partners', label: 'Партнери', perm: 'partners.view' },
      { to: '/crm', label: 'CRM', perm: 'partners.view', roles: ['owner', 'admin'] },
      { to: '/marketing', label: 'Маркетинг', perm: 'partners.edit', roles: ['owner', 'admin'] },
    ],
  },
  {
    title: 'Розширення',
    workspace: 'office',
    roles: ['owner', 'admin'],
    items: [
      { to: '/locations', label: 'Місця', perm: 'warehouse.view' },
      { to: '/serials', label: 'Серійники', perm: 'products.edit' },
      { to: '/repairs', label: 'Ремонт', perm: 'service.manage' },
      { to: '/production', label: 'Виробництво', perm: 'production.manage' },
      { to: '/shipping', label: 'ТТН', perm: 'integrations.manage' },
      { to: '/marketplace', label: 'Маркетплейси', perm: 'integrations.manage' },
      { to: '/messaging', label: 'Розсилки', perm: 'partners.edit' },
      { to: '/bank', label: 'Банк', perm: 'finance.view' },
      { to: '/payroll', label: 'Зарплата', perm: 'payroll.manage' },
      { to: '/tax', label: 'Податкові', perm: 'finance.edit' },
    ],
  },
  {
    title: 'Система',
    workspace: 'system',
    roles: ['owner', 'admin'],
    items: [
      { to: '/periods', label: 'Періоди', perm: 'settings.manage' },
      { to: '/templates', label: 'Шаблони', perm: 'settings.manage' },
      { to: '/company', label: 'Компанія', perm: 'settings.manage' },
      { to: '/audit', label: 'Аудит', perm: 'settings.manage' },
      { to: '/settings', label: 'Налаштування', perm: 'settings.manage' },
      { to: '/admin', label: 'Система / Діагностика', perm: 'settings.manage' },
    ],
  },
  {
    title: 'Сповіщення',
    workspace: ['office', 'system', 'stock', 'all'],
    items: [{ to: '/inbox', label: 'Inbox / сповіщення' }],
  },
]

function iconForPath(to: string) {
  if (to === '/' || to === '') return <IconHome size={18} />
  if (to.startsWith('/pos')) return <IconCash size={18} />
  if (to.includes('warehouse') || to.includes('stock') || to.includes('inventory')) return <IconWarehouse size={18} />
  if (to.includes('report') || to.includes('finance')) return <IconChart size={18} />
  if (to.includes('settings') || to.includes('admin') || to.includes('company')) return <IconSettings size={18} />
  if (to.includes('document') || to.includes('receipt') || to.includes('transfer')) return <IconDoc size={18} />
  return <IconDoc size={18} />
}

function workspaceMatches(groupWs: WorkspaceId | WorkspaceId[], ws: WorkspaceId) {
  if (ws === 'all') return true
  if (Array.isArray(groupWs)) return groupWs.includes(ws)
  return groupWs === ws
}

type NotifItem = {
  id: string
  kind: string
  title: string
  body: string
  link?: string
  isRead: boolean
  createdAt: string
}

function roleAllowed(roleCode: string | undefined, roles?: string[]) {
  if (!roles || roles.length === 0) return true
  if (!roleCode) return true
  if (roleCode === 'owner' || roleCode === 'admin') {
    return roles.includes(roleCode) || roles.includes('owner') || roles.includes('admin')
  }
  return roles.includes(roleCode)
}

function loadFavs(): string[] {
  try {
    return JSON.parse(localStorage.getItem('sft_nav_favs') || '[]') as string[]
  } catch {
    return []
  }
}

export function AppLayout() {
  const { user, logout, mustChangePassword, clearMustChangePassword, hasPermission } = useAuth()
  const brand = useBrand()
  const toastWarning = useToast((s) => s.warning)
  const toastError = useToast((s) => s.error)
  const toastInfo = useToast((s) => s.info)
  const online = useOnline()
  const navigate = useNavigate()
  const location = useLocation()
  const [palette, setPalette] = useState(false)
  const [helpOpen, setHelpOpen] = useState(false)
  const [hubState, setHubState] = useState<'connecting' | 'connected' | 'disconnected' | 'reconnecting'>(
    'disconnected',
  )
  const [theme, setTheme] = useState(() => localStorage.getItem('sft_theme') || 'dark')
  const [density, setDensity] = useState(() => localStorage.getItem('sft_density') || 'comfortable')
  const [notifOpen, setNotifOpen] = useState(false)
  const [unread, setUnread] = useState(0)
  const [latest, setLatest] = useState<NotifItem[]>([])
  const [toast, setToast] = useState<string | null>(null)
  const [navOpen, setNavOpen] = useState(false)
  const [navFilter, setNavFilter] = useState('')
  const [favs, setFavs] = useState<string[]>(loadFavs)
  const [pwdOpen, setPwdOpen] = useState(false)
  const [showOnboarding, setShowOnboarding] = useState(false)
  const [showAllModules, setShowAllModules] = useState(
    () => localStorage.getItem('sft_nav_all') === '1',
  )
  const [workspace, setWorkspace] = useState<WorkspaceId>(
    () => (localStorage.getItem('sft_workspace') as WorkspaceId) || 'office',
  )
  const [railCollapsed, setRailCollapsed] = useState(
    () => localStorage.getItem('sft_nav_rail') === '1',
  )
  const [fontScale, setFontScale] = useState(() => localStorage.getItem('sft_font_scale') || '100')
  const [highContrast, setHighContrast] = useState(() => localStorage.getItem('sft_contrast') === '1')

  const onIdleTimeout = useCallback(() => {
    // Wave 29: soft-lock if station PIN is set, else full logout
    try {
      if (localStorage.getItem('sft_station_pin')) {
        window.dispatchEvent(new Event('sft-soft-lock'))
        toastWarning('Касу заблоковано', 'Введіть PIN станції')
        return
      }
    } catch {
      /* ignore */
    }
    logout()
    navigate('/login?next=' + encodeURIComponent(location.pathname))
    toastWarning('Сесію завершено через неактивність')
  }, [logout, navigate, location.pathname, toastWarning])

  const { warning: idleWarning, dismissWarning } = useIdleTimeout({
    enabled: !!user,
    onTimeout: onIdleTimeout,
  })

  const filtered = useMemo(() => {
    const perms = user?.permissions
    const role = user?.roleCode
    const useRoleFilter = !showAllModules
    const q = navFilter.trim().toLowerCase()
    // Cashiers: role filter only (no workspace switcher). Others: workspace chip filter.
    const ws = showAllModules || role === 'cashier' ? 'all' : workspace
    return navGroups
      .filter((g) => {
        if (g.roles?.length === 1 && g.roles[0] === 'cashier' && role !== 'cashier') return false
        if (useRoleFilter && !roleAllowed(role, g.roles)) return false
        if (role !== 'cashier' && !showAllModules && !workspaceMatches(g.workspace, ws)) return false
        return true
      })
      .map((g) => ({
        ...g,
        items: g.items.filter(
          (i) =>
            canAccess(perms, i.perm, role) &&
            (!useRoleFilter || roleAllowed(role, i.roles ?? g.roles)) &&
            (!q || i.label.toLowerCase().includes(q) || i.to.toLowerCase().includes(q)),
        ),
      }))
      .filter((g) => g.items.length > 0)
  }, [user?.permissions, user?.roleCode, showAllModules, navFilter, workspace])

  const favoriteItems = useMemo(() => {
    const all = navGroups.flatMap((g) => g.items)
    const perms = user?.permissions
    const role = user?.roleCode
    return favs
      .map((to) => all.find((i) => i.to === to))
      .filter((i): i is NavItem => !!i && canAccess(perms, i.perm, role))
  }, [favs, user?.permissions, user?.roleCode])

  const recentItems = useMemo(() => {
    try {
      const paths = JSON.parse(localStorage.getItem('sft_recent') || '[]') as string[]
      const all = navGroups.flatMap((g) => g.items)
      const perms = user?.permissions
      const role = user?.roleCode
      return paths
        .map((to) => all.find((i) => i.to === to || (i.end && to === '/')))
        .filter((i): i is NavItem => !!i && canAccess(perms, i.perm, role))
        .slice(0, 5)
    } catch {
      return [] as NavItem[]
    }
  }, [user?.permissions, user?.roleCode, location.pathname])

  useEffect(() => {
    document.documentElement.dataset.theme = theme
    localStorage.setItem('sft_theme', theme)
  }, [theme])

  useEffect(() => {
    document.documentElement.dataset.density = density
    localStorage.setItem('sft_density', density)
  }, [density])

  useEffect(() => {
    document.documentElement.style.fontSize = `${fontScale}%`
    localStorage.setItem('sft_font_scale', fontScale)
  }, [fontScale])

  useEffect(() => {
    if (highContrast) document.documentElement.dataset.contrast = 'high'
    else delete document.documentElement.dataset.contrast
    localStorage.setItem('sft_contrast', highContrast ? '1' : '0')
  }, [highContrast])

  useEffect(() => {
    setNavOpen(false)
    setNotifOpen(false)
    const path = location.pathname
    if (!path || path === '/login') return
    try {
      const raw = JSON.parse(localStorage.getItem('sft_recent') || '[]') as string[]
      const next = [path, ...raw.filter((p) => p !== path)].slice(0, 8)
      localStorage.setItem('sft_recent', JSON.stringify(next))
    } catch {
      /* ignore */
    }
  }, [location.pathname])

  useEffect(() => {
    if (mustChangePassword) setPwdOpen(true)
  }, [mustChangePassword])

  useEffect(() => {
    // first-run onboarding for owners/admins only
    if (!user) return
    if (user.roleCode !== 'owner' && user.roleCode !== 'admin' && !hasPermission('settings.manage')) return
    if (localStorage.getItem('sft_onboard_done') === '1') return
    let cancelled = false
    import('../api/client').then(({ api }) =>
      api<{ completed: boolean }>('/api/onboarding/status')
        .then((s) => {
          if (!cancelled && !s.completed) setShowOnboarding(true)
          if (s.completed) localStorage.setItem('sft_onboard_done', '1')
        })
        .catch(() => {}),
    )
    return () => {
      cancelled = true
    }
  }, [user, hasPermission])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        setPalette(true)
      }
      if ((e.ctrlKey || e.metaKey) && e.key === '/') {
        e.preventDefault()
        setHelpOpen(true)
      }
      if (e.key === 'F1') {
        e.preventDefault()
        setHelpOpen(true)
      }
      if (e.key === 'Escape') {
        setPalette(false)
        setNotifOpen(false)
        setNavOpen(false)
        setHelpOpen(false)
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  useEffect(() => {
    const unsub = onSessionEvent((ev) => {
      if (ev.type === 'forbidden') toastError('Немає доступу', ev.message)
    })
    return () => {
      unsub()
    }
  }, [toastError])

  useEffect(() => {
    if (!online) toastWarning('Немає мережі', 'Працюєте офлайн (каса збереже чергу)')
  }, [online, toastWarning])

  // Global SignalR (live stock / toasts / documents)
  useEffect(() => {
    if (!user) {
      void stopRealtime()
      setHubState('disconnected')
      return
    }
    setRealtimeHandlers({
      onConnection: setHubState,
      onToast: (t) => toastInfo(t.title, t.body),
      onDocumentEvent: (d) => {
        if (d.action === 'posted' || d.action === 'cancelled') {
          toastInfo(`Документ ${d.number}`, d.action === 'posted' ? 'проведено' : 'скасовано')
        }
      },
    })
    void startRealtime()
    return () => {
      /* keep connection while app shell lives */
    }
  }, [user, toastInfo])

  useEffect(() => {
    const flush = async () => {
      const raw = localStorage.getItem('sft_pos_offline_queue')
      if (!raw || !navigator.onLine) return
      try {
        const queue = JSON.parse(raw) as { clientKey: string; document: unknown }[]
        if (!queue.length) return
        const { api } = await import('../api/client')
        const left: typeof queue = []
        for (const item of queue) {
          try {
            await api('/api/offline/enqueue', {
              method: 'POST',
              body: JSON.stringify(item),
            })
          } catch {
            left.push(item)
          }
        }
        localStorage.setItem('sft_pos_offline_queue', JSON.stringify(left))
      } catch {
        /* ignore */
      }
    }
    window.addEventListener('online', flush)
    flush()
    return () => window.removeEventListener('online', flush)
  }, [])

  useEffect(() => {
    const code = localStorage.getItem('sft_station_code')
    if (!code) return
    let alive = true
    const beat = async () => {
      try {
        const { api } = await import('../api/client')
        await api('/api/stations/heartbeat', {
          method: 'POST',
          body: JSON.stringify({
            code,
            userLogin: user?.login,
            hostName: typeof window !== 'undefined' ? window.location.hostname : null,
          }),
        })
      } catch {
        /* station not registered */
      }
    }
    beat()
    const t = setInterval(() => {
      if (alive) void beat()
    }, 60_000)
    return () => {
      alive = false
      clearInterval(t)
    }
  }, [user?.login])

  useEffect(() => {
    let alive = true
    const load = async () => {
      try {
        const { api } = await import('../api/client')
        const s = await api<{ unread: number; latest: NotifItem[] }>('/api/notifications/summary')
        if (!alive) return
        if (s.unread > unread && unread > 0) {
          setToast(s.latest.find((n) => !n.isRead)?.title || 'Нове сповіщення')
          setTimeout(() => setToast(null), 4000)
        }
        setUnread(s.unread)
        setLatest(s.latest)
      } catch {
        /* ignore */
      }
    }
    load()
    const t = setInterval(load, 45000)
    return () => {
      alive = false
      clearInterval(t)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  function toggleFav(to: string) {
    setFavs((prev) => {
      const next = prev.includes(to) ? prev.filter((x) => x !== to) : [...prev, to].slice(0, 12)
      localStorage.setItem('sft_nav_favs', JSON.stringify(next))
      return next
    })
  }

  return (
    <div
      className={`shell${navOpen ? ' nav-open' : ''}${density === 'compact' ? ' density-compact' : ''}${railCollapsed ? ' rail-collapsed' : ''}`}
      style={
        railCollapsed
          ? ({ ['--sidebar-w' as string]: 'var(--sidebar-rail)' } as CSSProperties)
          : undefined
      }
    >
      <a className="skip-link" href="#main-content">
        До змісту
      </a>
      <header className="mobile-topbar">
        <button
          type="button"
          className="btn btn-ghost mobile-menu-btn"
          aria-label={navOpen ? 'Закрити меню' : 'Відкрити меню'}
          aria-expanded={navOpen}
          onClick={() => setNavOpen((v) => !v)}
        >
          {navOpen ? <IconX size={20} /> : <IconMenu size={20} />}
        </button>
        <div className="mobile-brand">
          <span className="brand-mark sm">{brand.mark || 'ТС'}</span>
          <span className="brand-name">{brand.name || 'Торг Софт'}</span>
        </div>
        <button
          type="button"
          className="btn btn-ghost mobile-search-btn"
          aria-label="Пошук"
          onClick={() => setPalette(true)}
        >
          <IconSearch size={18} />
        </button>
      </header>

      {navOpen && (
        <button
          type="button"
          className="nav-backdrop"
          aria-label="Закрити меню"
          onClick={() => setNavOpen(false)}
        />
      )}

      <aside className="sidebar" aria-label="Головне меню" data-testid="app-sidebar">
        <div className="brand">
          {brand.logoDataUrl ? (
            <img src={brand.logoDataUrl} alt="" className="brand-mark brand-logo" />
          ) : (
            <div className="brand-mark">{brand.mark || 'ТС'}</div>
          )}
          {!railCollapsed && (
            <div>
              <div className="brand-name">{brand.name || 'Торг Софт'}</div>
              <div className="brand-sub">SoftForTorg · v3.0</div>
            </div>
          )}
        </div>
        <button
          className="btn btn-ghost nav-action"
          type="button"
          onClick={() => {
            setRailCollapsed((v) => {
              localStorage.setItem('sft_nav_rail', v ? '0' : '1')
              return !v
            })
          }}
          title={railCollapsed ? 'Розгорнути меню' : 'Згорнути в іконки'}
          data-testid="nav-rail-toggle"
        >
          <IconPanelLeft size={16} />
          {!railCollapsed && <span>Згорнути</span>}
        </button>
        <button className="btn btn-ghost nav-action" type="button" onClick={() => setPalette(true)}>
          <IconSearch size={16} />
          {!railCollapsed && (
            <>
              Пошук <kbd className="kbd">Ctrl+K</kbd>
            </>
          )}
        </button>
        {!railCollapsed && (
          <input
            className="nav-filter"
            type="search"
            placeholder="Фільтр меню…"
            value={navFilter}
            onChange={(e) => setNavFilter(e.target.value)}
            aria-label="Фільтр меню"
          />
        )}
        {user?.roleCode !== 'cashier' && !railCollapsed && (
          <div className="workspace-switch" data-testid="workspace-switch" role="tablist" aria-label="Робоча зона">
            {WORKSPACES.map((w) => (
              <button
                key={w.id}
                type="button"
                role="tab"
                aria-selected={workspace === w.id || (showAllModules && w.id === 'all')}
                className={`workspace-chip${(showAllModules ? w.id === 'all' : workspace === w.id) ? ' active' : ''}`}
                onClick={() => {
                  if (w.id === 'all') {
                    setShowAllModules(true)
                    localStorage.setItem('sft_nav_all', '1')
                  } else {
                    setShowAllModules(false)
                    localStorage.setItem('sft_nav_all', '0')
                    setWorkspace(w.id)
                    localStorage.setItem('sft_workspace', w.id)
                  }
                }}
              >
                {w.label}
              </button>
            ))}
          </div>
        )}
        <nav className="nav">
          {favoriteItems.length > 0 && !navFilter && (
            <div className="nav-group">
              {!railCollapsed && <div className="nav-group-title">Обране</div>}
              {favoriteItems.map((item) => (
                <div key={`fav-${item.to}`} className="nav-link-row">
                  <NavLink
                    to={item.to}
                    end={item.end}
                    className={({ isActive }) => (isActive ? 'nav-link active' : 'nav-link')}
                    title={item.label}
                  >
                    <span className="nav-link-icon">{iconForPath(item.to)}</span>
                    {!railCollapsed && <span>{item.label}</span>}
                  </NavLink>
                  {!railCollapsed && (
                    <button
                      type="button"
                      className="nav-fav active"
                      title="Прибрати з обраного"
                      onClick={() => toggleFav(item.to)}
                    >
                      <IconStar size={14} filled />
                    </button>
                  )}
                </div>
              ))}
            </div>
          )}
          {recentItems.length > 0 && !navFilter && !railCollapsed && (
            <div className="nav-group">
              <div className="nav-group-title">Нещодавні</div>
              {recentItems.map((item) => (
                <NavLink
                  key={`recent-${item.to}`}
                  to={item.to}
                  end={item.end}
                  className={({ isActive }) => (isActive ? 'nav-link active' : 'nav-link')}
                >
                  <span className="nav-link-icon">{iconForPath(item.to)}</span>
                  <span>{item.label}</span>
                </NavLink>
              ))}
            </div>
          )}
          {filtered.map((g) => (
            <div key={g.title} className="nav-group">
              {!railCollapsed && <div className="nav-group-title">{g.title}</div>}
              {g.items.map((item) => (
                <div key={item.to} className="nav-link-row">
                  <NavLink
                    to={item.to}
                    end={item.end}
                    className={({ isActive }) => (isActive ? 'nav-link active' : 'nav-link')}
                    title={item.label}
                  >
                    <span className="nav-link-icon">{iconForPath(item.to)}</span>
                    {!railCollapsed && <span>{item.label}</span>}
                  </NavLink>
                  {!railCollapsed && (
                    <button
                      type="button"
                      className={`nav-fav${favs.includes(item.to) ? ' active' : ''}`}
                      title={favs.includes(item.to) ? 'Прибрати' : 'В обране'}
                      onClick={() => toggleFav(item.to)}
                    >
                      <IconStar size={14} filled={favs.includes(item.to)} />
                    </button>
                  )}
                </div>
              ))}
            </div>
          ))}
          {filtered.length === 0 && !railCollapsed && (
            <div className="muted" style={{ padding: '0.75rem' }}>
              Нічого не знайдено
            </div>
          )}
        </nav>
        <div className="sidebar-footer">
          <button
            className="btn btn-ghost notif-btn"
            type="button"
            onClick={() => setNotifOpen((v) => !v)}
            title="Сповіщення"
          >
            <IconBell size={16} />
            {!railCollapsed && <span>Сповіщення</span>}
            {unread > 0 && <span className="notif-badge">{unread > 99 ? '99+' : unread}</span>}
          </button>
          {notifOpen && (
            <div className="notif-panel card">
              {latest.length === 0 && <div className="muted">Немає сповіщень</div>}
              {latest.map((n) => (
                <div key={n.id} className={`notif-item${n.isRead ? ' read' : ''}`}>
                  <strong>{n.title}</strong>
                  <div className="muted">{n.body}</div>
                  <div className="toolbar" style={{ marginTop: 4 }}>
                    {n.link && (
                      <button
                        className="btn btn-ghost"
                        type="button"
                        onClick={() => {
                          navigate(n.link!)
                          setNotifOpen(false)
                        }}
                      >
                        Відкрити
                      </button>
                    )}
                    {!n.isRead && (
                      <button
                        className="btn btn-ghost"
                        type="button"
                        onClick={async () => {
                          const { api } = await import('../api/client')
                          await api(`/api/notifications/${n.id}/read`, { method: 'POST' })
                          setLatest((prev) =>
                            prev.map((x) => (x.id === n.id ? { ...x, isRead: true } : x)),
                          )
                          setUnread((u) => Math.max(0, u - 1))
                        }}
                      >
                        OK
                      </button>
                    )}
                  </div>
                </div>
              ))}
              {unread > 0 && (
                <button
                  className="btn btn-ghost"
                  type="button"
                  style={{ width: '100%' }}
                  onClick={async () => {
                    const { api } = await import('../api/client')
                    await api('/api/notifications/read-all', { method: 'POST' })
                    setUnread(0)
                    setLatest((prev) => prev.map((x) => ({ ...x, isRead: true })))
                  }}
                >
                  Прочитати всі
                </button>
              )}
              <button
                className="btn btn-ghost"
                type="button"
                style={{ width: '100%' }}
                data-testid="notif-open-inbox"
                onClick={() => {
                  navigate('/inbox')
                  setNotifOpen(false)
                }}
              >
                Відкрити Inbox →
              </button>
            </div>
          )}
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => setTheme((t) => (t === 'dark' ? 'light' : 'dark'))}
            title="Тема"
          >
            {theme === 'dark' ? <IconMoon size={16} /> : <IconSun size={16} />}
            {!railCollapsed && <span>Тема: {theme === 'dark' ? 'темна' : 'світла'}</span>}
          </button>
          {!railCollapsed && (
            <button
              className="btn btn-ghost"
              type="button"
              onClick={() => setDensity((d) => (d === 'compact' ? 'comfortable' : 'compact'))}
            >
              Щільність: {density === 'compact' ? 'компакт' : 'звичайна'}
            </button>
          )}
          {!railCollapsed && (
            <button
              className="btn btn-ghost"
              type="button"
              data-testid="font-scale-toggle"
              onClick={() =>
                setFontScale((s) => (s === '100' ? '112' : s === '112' ? '125' : '100'))
              }
            >
              Шрифт: {fontScale}%
            </button>
          )}
          {!railCollapsed && (
            <button
              className="btn btn-ghost"
              type="button"
              data-testid="contrast-toggle"
              onClick={() => setHighContrast((v) => !v)}
            >
              Контраст: {highContrast ? 'високий' : 'звич.'}
            </button>
          )}
          {!railCollapsed && (
            <button className="btn btn-ghost" type="button" onClick={() => setPwdOpen(true)}>
              Змінити пароль
            </button>
          )}
          {!railCollapsed && (
            <div className="user-block">
              <div className="user-name">{user?.displayName}</div>
              <div className="user-role muted">{user?.roleName}</div>
            </div>
          )}
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => {
              logout()
              navigate('/login')
            }}
          >
            {!railCollapsed ? 'Вийти' : '⎋'}
          </button>
        </div>
      </aside>

      <main className="main" id="main-content">
        <div className="main-status-bar">
          <span className={`net-pill${online ? ' on' : ' off'}`} data-testid="net-pill">
            {online ? '● Онлайн' : '○ Офлайн'}
          </span>
          <span
            className={`net-pill hub-${hubState}`}
            data-testid="hub-pill"
            title="SignalR live"
          >
            {hubState === 'connected'
              ? '⚡ Live'
              : hubState === 'reconnecting'
                ? '… Live'
                : hubState === 'connecting'
                  ? '… Hub'
                  : '○ Hub'}
          </span>
          <button type="button" className="btn btn-ghost status-help" onClick={() => setHelpOpen(true)}>
            Довідка F1
          </button>
        </div>
        {!online && (
          <div className="security-banner offline-banner" role="status">
            <strong>Немає зʼєднання з мережею</strong>
            <div className="muted" style={{ fontSize: '0.9rem' }}>
              Каса може зберегти продажі в локальну чергу (F12). Інші модулі — після відновлення звʼязку.
            </div>
          </div>
        )}
        {idleWarning && (
          <div className="security-banner" role="status">
            <div>
              <strong>Сесія скоро завершиться</strong>
              <div className="muted" style={{ fontSize: '0.9rem' }}>
                Давно немає активності. Рух миші або клавіша — продовжити.
              </div>
            </div>
            <button className="btn btn-primary" type="button" onClick={dismissWarning}>
              Я тут
            </button>
          </div>
        )}
        {mustChangePassword && (
          <div className="security-banner" role="status">
            <div>
              <strong>Змініть пароль за замовчуванням</strong>
              <div className="muted" style={{ fontSize: '0.9rem' }}>
                Обліковий запис використовує небезпечний пароль.
              </div>
            </div>
            <div className="toolbar" style={{ margin: 0 }}>
              <button className="btn btn-primary" type="button" onClick={() => setPwdOpen(true)}>
                Змінити зараз
              </button>
              <button className="btn btn-ghost" type="button" onClick={clearMustChangePassword}>
                Пізніше
              </button>
            </div>
          </div>
        )}
        {toast && (
          <div className="toast-banner" role="status">
            {toast}
            <button type="button" className="toast-close" onClick={() => setToast(null)} aria-label="Закрити">
              ×
            </button>
          </div>
        )}
        <ErrorBoundary fallbackTitle="Помилка на цій сторінці">
          <Outlet />
        </ErrorBoundary>
      </main>
      <MobileBottomNav />
      <CoachMarks />
      <CommandPalette open={palette} onClose={() => setPalette(false)} />
      <ShortcutsHelp open={helpOpen} onClose={() => setHelpOpen(false)} />
      <ChangePasswordModal
        open={pwdOpen}
        forced={mustChangePassword}
        onClose={() => setPwdOpen(false)}
      />
      {showOnboarding && (
        <OnboardingWizard
          onDone={() => {
            localStorage.setItem('sft_onboard_done', '1')
            setShowOnboarding(false)
          }}
        />
      )}
    </div>
  )
}
