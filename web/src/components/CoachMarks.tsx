import { useEffect, useMemo, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { useAuth } from '../store/auth'
import './CoachMarks.css'

type Tip = {
  id: string
  roles?: string[]
  paths?: string[]
  title: string
  body: string
}

const TIPS: Tip[] = [
  {
    id: 'pos-scan',
    roles: ['cashier', 'owner', 'admin'],
    paths: ['/pos'],
    title: 'Сканер завжди в фокусі',
    body: 'F4 — повернути фокус на скан. F8 готівка, F10 картка, F9 відкласти чек.',
  },
  {
    id: 'dashboard-kpi',
    roles: ['owner', 'admin', 'merchandiser', 'viewer'],
    paths: ['/'],
    title: 'Клікабельні показники',
    body: 'Натисніть KPI, щоб перейти до звітів, складу або каси. Ctrl+K — швидкий пошук.',
  },
  {
    id: 'products-inline',
    roles: ['owner', 'admin', 'merchandiser'],
    paths: ['/products'],
    title: 'Швидке редагування',
    body: 'Клік по комірці — inline-редагування. Enter зберегти, Esc скасувати.',
  },
  {
    id: 'doc-scan',
    roles: ['owner', 'admin', 'merchandiser'],
    paths: ['/receipts', '/transfers', '/writeoffs', '/invoices'],
    title: 'Документи зі сканом',
    body: 'Скануйте штрихкод у верхньому полі. Чернетка зберігається автоматично.',
  },
  {
    id: 'nav-workspaces',
    roles: ['owner', 'admin', 'merchandiser'],
    title: 'Робочі зони',
    body: 'Перемикайте Каса / Склад / Офіс / Система у sidebar. ★ — обране.',
  },
]

const DONE_KEY = 'sft_coach_done'

function loadDone(): Set<string> {
  try {
    return new Set(JSON.parse(localStorage.getItem(DONE_KEY) || '[]') as string[])
  } catch {
    return new Set()
  }
}

export function CoachMarks() {
  const { user } = useAuth()
  const location = useLocation()
  const [done, setDone] = useState(loadDone)
  const [dismissed, setDismissed] = useState(false)

  const tip = useMemo(() => {
    if (!user || dismissed) return null
    const role = user.roleCode
    return (
      TIPS.find((t) => {
        if (done.has(t.id)) return false
        if (t.roles && role && !t.roles.includes(role) && role !== 'owner' && role !== 'admin') return false
        if (t.paths && !t.paths.some((p) => location.pathname === p || (p !== '/' && location.pathname.startsWith(p))))
          return false
        return true
      }) || null
    )
  }, [user, location.pathname, done, dismissed])

  useEffect(() => {
    setDismissed(false)
  }, [location.pathname])

  if (!tip) return null

  function dismiss(permanent: boolean) {
    if (permanent && tip) {
      const next = new Set(done)
      next.add(tip.id)
      localStorage.setItem(DONE_KEY, JSON.stringify([...next]))
      setDone(next)
    }
    setDismissed(true)
  }

  return (
    <div className="coach-mark card" role="status" data-testid="coach-mark" data-coach-id={tip.id}>
      <div className="coach-mark-body">
        <strong>{tip.title}</strong>
        <div className="muted">{tip.body}</div>
      </div>
      <div className="coach-mark-actions">
        <button type="button" className="btn btn-ghost" onClick={() => dismiss(false)}>
          Пізніше
        </button>
        <button type="button" className="btn btn-primary" onClick={() => dismiss(true)} data-testid="coach-got-it">
          Зрозуміло
        </button>
      </div>
    </div>
  )
}
