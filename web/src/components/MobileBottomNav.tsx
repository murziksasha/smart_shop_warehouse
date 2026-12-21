import type { ReactNode } from 'react'
import { NavLink } from 'react-router-dom'
import { useAuth, canAccess } from '../store/auth'
import { IconCash, IconHome, IconPackage, IconScan, IconUser, IconWarehouse } from './Icons'
import './MobileBottomNav.css'

type Item = { to: string; label: string; icon: ReactNode; perm?: string | string[]; end?: boolean }

function queueBadge(): number {
  try {
    const pos = (JSON.parse(localStorage.getItem('sft_pos_offline_queue') || '[]') as unknown[]).length
    const inv = (JSON.parse(localStorage.getItem('sft_inv_queue') || '[]') as unknown[]).length
    return pos + inv
  } catch {
    return 0
  }
}

export function MobileBottomNav() {
  const { user } = useAuth()
  const role = user?.roleCode
  const perms = user?.permissions
  const offlineN = queueBadge()

  const items: (Item & { badge?: number })[] =
    role === 'cashier'
      ? [
          { to: '/pos', label: 'Каса', icon: <IconCash size={20} />, perm: 'pos.use', badge: offlineN || undefined },
          { to: '/products', label: 'Товари', icon: <IconPackage size={20} />, perm: 'products.view' },
          { to: '/returns', label: 'Поверн.', icon: <IconScan size={20} />, perm: 'pos.use' },
        ]
      : [
          { to: '/', label: 'Огляд', icon: <IconHome size={20} />, end: true },
          { to: '/pos', label: 'Каса', icon: <IconCash size={20} />, perm: 'pos.use', badge: offlineN || undefined },
          { to: '/warehouse', label: 'Склад', icon: <IconWarehouse size={20} />, perm: 'warehouse.view' },
          { to: '/mobile/inventory', label: 'Скан', icon: <IconScan size={20} />, perm: 'documents.post' },
          { to: '/settings', label: 'Я', icon: <IconUser size={20} />, perm: 'settings.manage' },
        ]

  const visible = items.filter((i) => canAccess(perms, i.perm, role))
  if (visible.length === 0) return null

  return (
    <nav className="mobile-bottom-nav" aria-label="Мобільна навігація" data-testid="mobile-bottom-nav">
      {visible.map((item) => (
        <NavLink
          key={item.to}
          to={item.to}
          end={item.end}
          className={({ isActive }) => `mbn-item${isActive ? ' active' : ''}`}
        >
          <span className="mbn-icon">
            {item.icon}
            {item.badge != null && item.badge > 0 && (
              <span className="mbn-badge" data-testid="mbn-offline-badge">
                {item.badge > 9 ? '9+' : item.badge}
              </span>
            )}
          </span>
          <span className="mbn-label">{item.label}</span>
        </NavLink>
      ))}
    </nav>
  )
}
