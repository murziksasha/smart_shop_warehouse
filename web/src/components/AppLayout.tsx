import { useEffect, useMemo, useState } from 'react'
import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useAuth } from '../store/auth'
import { CommandPalette } from '../pages/Wave4Pages'
import './AppLayout.css'

type NavItem = { to: string; label: string; end?: boolean; perm?: string | string[]; roles?: string[] }

/** Wave 18: role-focused nav — full list still available via Ctrl+K / «Усі модулі». */
const navGroups: { title: string; items: NavItem[]; roles?: string[] }[] = [
  {
    title: 'Каса',
    roles: ['cashier'],
    items: [
      { to: '/pos', label: 'Каса (POS)', perm: 'pos.use' },
      { to: '/returns', label: 'Повернення', perm: 'pos.use' },
      { to: '/products', label: 'Товари (пошук)', perm: 'products.view' },
    ],
  },
  {
    title: 'Основне',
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
    title: 'Операції',
    roles: ['owner', 'admin', 'merchandiser'],
    items: [
      { to: '/receipts', label: 'Прихід', perm: 'documents.post' },
      { to: '/transfers', label: 'Переміщення', perm: 'documents.post' },
      { to: '/store-orders', label: 'Замовлення точки', perm: 'documents.post', roles: ['owner', 'admin'] },
      { to: '/supplier-orders', label: 'Зам. постачальнику', perm: 'documents.post' },
      { to: '/invoices', label: 'Рахунки', perm: 'documents.post', roles: ['owner', 'admin'] },
      { to: '/assembly', label: 'Комплектація', perm: 'documents.post', roles: ['owner', 'admin', 'merchandiser'] },
      { to: '/returns', label: 'Повернення', perm: 'pos.use', roles: ['owner', 'admin'] },
      { to: '/writeoffs', label: 'Списання', perm: 'documents.post' },
      { to: '/inventory', label: 'Інвентаризація', perm: 'documents.post' },
      { to: '/revaluation', label: 'Переоцінка', perm: 'documents.post' },
      { to: '/mobile/inventory', label: 'Моб. інвент.', perm: 'documents.post' },
    ],
  },
  {
    title: 'Мережа / CRM',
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
      { to: '/stock-limits', label: 'Мін. залишки', perm: 'warehouse.view' },
      { to: '/tax', label: 'Податкові', perm: 'finance.edit' },
    ],
  },
  {
    title: 'Система',
    roles: ['owner', 'admin'],
    items: [
      { to: '/periods', label: 'Періоди', perm: 'settings.manage' },
      { to: '/templates', label: 'Шаблони', perm: 'settings.manage' },
      { to: '/company', label: 'Компанія', perm: 'settings.manage' },
      { to: '/settings', label: 'Налаштування', perm: 'settings.manage' },
      { to: '/admin', label: 'Система / Діагностика', perm: 'settings.manage' },
    ],
  },
]

function canAccess(perms: string[] | undefined, need?: string | string[]) {
  if (!need) return true
  if (!perms || perms.length === 0) return true // no claims = full (dev)
  const needList = Array.isArray(need) ? need : [need]
  return needList.some((p) => perms.includes(p))
}

type NotifItem = { id: string; kind: string; title: string; body: string; link?: string; isRead: boolean; createdAt: string }

function roleAllowed(roleCode: string | undefined, roles?: string[]) {
  if (!roles || roles.length === 0) return true
  if (!roleCode) return true
  // owners see everything tagged for owner/admin
  if (roleCode === 'owner' || roleCode === 'admin') {
    return roles.includes(roleCode) || roles.includes('owner') || roles.includes('admin')
  }
  return roles.includes(roleCode)
}

export function AppLayout() {
  const { user, logout } = useAuth()
  const navigate = useNavigate()
  const [palette, setPalette] = useState(false)
  const [theme, setTheme] = useState(() => localStorage.getItem('sft_theme') || 'dark')
  const [notifOpen, setNotifOpen] = useState(false)
  const [unread, setUnread] = useState(0)
  const [latest, setLatest] = useState<NotifItem[]>([])
  const [toast, setToast] = useState<string | null>(null)
  const [showAllModules, setShowAllModules] = useState(
    () => localStorage.getItem('sft_nav_all') === '1',
  )

  const filtered = useMemo(() => {
    const perms = user?.permissions
    const role = user?.roleCode
    const useRoleFilter = !showAllModules
    return navGroups
      .filter((g) => {
        // cashier-only group never shown to other roles (even in «Усі модулі»)
        if (g.roles?.length === 1 && g.roles[0] === 'cashier' && role !== 'cashier') return false
        if (!useRoleFilter) return true
        return roleAllowed(role, g.roles)
      })
      .map((g) => ({
        ...g,
        items: g.items.filter(
          (i) =>
            canAccess(perms, i.perm) &&
            (!useRoleFilter || roleAllowed(role, i.roles ?? g.roles)),
        ),
      }))
      .filter((g) => g.items.length > 0)
  }, [user?.permissions, user?.roleCode, showAllModules])

  useEffect(() => {
    document.documentElement.dataset.theme = theme
    localStorage.setItem('sft_theme', theme)
  }, [theme])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        setPalette(true)
      }
      if (e.key === 'Escape') {
        setPalette(false)
        setNotifOpen(false)
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  // hybrid: flush offline sale queue when online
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

  // wave 13: station heartbeat (optional localStorage sft_station_code)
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

  // notifications poll (wave 6)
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

  return (
    <div className="shell">
      <aside className="sidebar">
        <div className="brand">
          <div className="brand-mark">ТС</div>
          <div>
            <div className="brand-name">Торг Софт</div>
            <div className="brand-sub">SoftForTorg · v2.7</div>
          </div>
        </div>
        <button
          className="btn btn-ghost"
          type="button"
          style={{ margin: '0 0.5rem 0.5rem', width: 'calc(100% - 1rem)' }}
          onClick={() => setPalette(true)}
        >
          Пошук Ctrl+K
        </button>
        {user?.roleCode !== 'cashier' && (
          <button
            className="btn btn-ghost"
            type="button"
            style={{ margin: '0 0.5rem 0.5rem', width: 'calc(100% - 1rem)', fontSize: '0.85rem' }}
            onClick={() => {
              setShowAllModules((v) => {
                const next = !v
                localStorage.setItem('sft_nav_all', next ? '1' : '0')
                return next
              })
            }}
          >
            {showAllModules ? 'Стисле меню' : 'Усі модулі'}
          </button>
        )}
        <nav className="nav">
          {filtered.map((g) => (
            <div key={g.title} className="nav-group">
              <div className="nav-group-title">{g.title}</div>
              {g.items.map((item) => (
                <NavLink
                  key={item.to}
                  to={item.to}
                  end={item.end}
                  className={({ isActive }) => (isActive ? 'nav-link active' : 'nav-link')}
                >
                  {item.label}
                </NavLink>
              ))}
            </div>
          ))}
        </nav>
        <div className="sidebar-footer">
          <button
            className="btn btn-ghost"
            type="button"
            style={{ position: 'relative', width: '100%' }}
            onClick={() => setNotifOpen((v) => !v)}
          >
            Сповіщення {unread > 0 ? `(${unread})` : ''}
          </button>
          {notifOpen && (
            <div className="card" style={{ margin: '0.35rem 0', maxHeight: 220, overflow: 'auto', fontSize: '0.85rem' }}>
              {latest.length === 0 && <div className="muted">Немає сповіщень</div>}
              {latest.map((n) => (
                <div key={n.id} style={{ marginBottom: 8, opacity: n.isRead ? 0.6 : 1 }}>
                  <strong>{n.title}</strong>
                  <div className="muted">{n.body}</div>
                  <div className="toolbar" style={{ marginTop: 4 }}>
                    {n.link && (
                      <button className="btn btn-ghost" type="button" onClick={() => { navigate(n.link!); setNotifOpen(false) }}>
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
                          setLatest((prev) => prev.map((x) => (x.id === n.id ? { ...x, isRead: true } : x)))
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
            </div>
          )}
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => setTheme((t) => (t === 'dark' ? 'light' : 'dark'))}
          >
            Тема: {theme === 'dark' ? 'темна' : 'світла'}
          </button>
          <div className="user-block">
            <div className="user-name">{user?.displayName}</div>
            <div className="user-role muted">{user?.roleName}</div>
          </div>
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => {
              logout()
              navigate('/login')
            }}
          >
            Вийти
          </button>
        </div>
      </aside>
      <main className="main">
        {toast && (
          <div className="card" style={{ marginBottom: '0.75rem', borderColor: 'rgba(59,130,246,0.5)' }}>
            {toast}
          </div>
        )}
        <Outlet />
      </main>
      <CommandPalette open={palette} onClose={() => setPalette(false)} />
    </div>
  )
}
