import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
import { fetchPage } from '../api/paging'
import { PageHeader } from '../components/PageHeader'
import { ErrorPanel } from '../components/ErrorPanel'
import { EmptyState } from '../components/EmptyState'
import { useToast } from '../store/toast'

type Notif = {
  id: string
  kind: string
  title: string
  body?: string
  link?: string
  isRead: boolean
  createdAt: string
}

export function InboxPage() {
  const toast = useToast()
  const [items, setItems] = useState<Notif[]>([])
  const [total, setTotal] = useState(0)
  const [unread, setUnread] = useState(0)
  const [unreadOnly, setUnreadOnly] = useState(false)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [page, setPage] = useState(0)
  const pageSize = 40

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const res = await fetchPage<Notif>('/api/notifications/page', {
        unreadOnly: unreadOnly ? 'true' : undefined,
        skip: page * pageSize,
        take: pageSize,
      })
      setItems(res.items)
      setTotal(res.total)
      setUnread((res as { unread?: number }).unread ?? res.items.filter((n) => !n.isRead).length)
    } catch (e) {
      // fallback list
      try {
        const list = await api<Notif[]>('/api/notifications')
        setItems(list)
        setTotal(list.length)
        setUnread(list.filter((n) => !n.isRead).length)
      } catch (e2) {
        setError(e2 instanceof Error ? e2.message : e instanceof Error ? e.message : 'Помилка')
      }
    } finally {
      setLoading(false)
    }
  }, [unreadOnly, page])

  useEffect(() => {
    void load()
  }, [load])

  async function markRead(id: string) {
    await api(`/api/notifications/${id}/read`, { method: 'POST' })
    await load()
  }

  async function markAll() {
    await api('/api/notifications/read-all', { method: 'POST' })
    toast.success('Усі прочитано')
    await load()
  }

  async function remove(id: string) {
    try {
      await api(`/api/notifications/${id}`, { method: 'DELETE' })
      await load()
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Не вдалося видалити')
    }
  }

  async function refresh() {
    try {
      await api('/api/notifications/refresh', { method: 'POST' })
      toast.success('Оновлено з сервера')
      setPage(0)
      await load()
    } catch {
      await load()
    }
  }

  return (
    <div data-testid="inbox-page">
      <PageHeader
        title="Сповіщення"
        subtitle={`Inbox · непрочитаних: ${unread} · усього: ${total}`}
        breadcrumbs={[{ label: 'Огляд', to: '/' }, { label: 'Сповіщення' }]}
        actions={
          <div className="toolbar" style={{ margin: 0 }}>
            <button type="button" className="btn btn-ghost" data-testid="inbox-refresh" onClick={() => void refresh()}>
              Оновити
            </button>
            <button type="button" className="btn btn-ghost" data-testid="inbox-read-all" onClick={() => void markAll()}>
              Прочитати всі
            </button>
          </div>
        }
      />
      {error && <ErrorPanel message={error} onRetry={() => void load()} />}

      <div className="toolbar">
        <button
          type="button"
          className={`chip${unreadOnly ? ' active' : ''}`}
          data-testid="inbox-unread-only"
          onClick={() => {
            setUnreadOnly((v) => !v)
            setPage(0)
          }}
        >
          Лише непрочитані
        </button>
        <button type="button" className="btn btn-ghost" disabled={loading} onClick={() => void load()}>
          Перезавантажити
        </button>
      </div>

      {loading && !items.length ? (
        <p className="muted">Завантаження…</p>
      ) : items.length === 0 ? (
        <EmptyState title="Немає сповіщень" description="Система покаже LOW, agent offline, зміни" />
      ) : (
        <div className="card" style={{ padding: 0 }} data-testid="inbox-list">
          <ul style={{ listStyle: 'none', margin: 0, padding: 0 }}>
            {items.map((n) => (
              <li
                key={n.id}
                data-testid="inbox-item"
                style={{
                  padding: '12px 16px',
                  borderBottom: '1px solid var(--border, #333)',
                  background: n.isRead ? undefined : 'color-mix(in srgb, var(--accent) 8%, transparent)',
                }}
              >
                <div style={{ display: 'flex', justifyContent: 'space-between', gap: 12, flexWrap: 'wrap' }}>
                  <div>
                    <div style={{ fontWeight: 600 }}>
                      {!n.isRead && (
                        <span className="badge badge-draft" style={{ marginRight: 6 }}>
                          NEW
                        </span>
                      )}
                      <code style={{ fontSize: '0.75rem', marginRight: 6 }}>{n.kind}</code>
                      {n.title}
                    </div>
                    {n.body && (
                      <div className="muted" style={{ fontSize: '0.9rem', marginTop: 4 }}>
                        {n.body}
                      </div>
                    )}
                    <div className="muted" style={{ fontSize: '0.8rem', marginTop: 4 }}>
                      {new Date(n.createdAt).toLocaleString('uk-UA')}
                    </div>
                  </div>
                  <div className="toolbar" style={{ margin: 0 }}>
                    {n.link && (
                      <Link className="btn btn-ghost" to={n.link} onClick={() => void markRead(n.id)}>
                        Відкрити
                      </Link>
                    )}
                    {!n.isRead && (
                      <button type="button" className="btn btn-ghost" onClick={() => void markRead(n.id)}>
                        Прочитано
                      </button>
                    )}
                    <button type="button" className="btn btn-ghost" onClick={() => void remove(n.id)}>
                      ✕
                    </button>
                  </div>
                </div>
              </li>
            ))}
          </ul>
        </div>
      )}

      {total > pageSize && (
        <div className="toolbar" style={{ marginTop: 12 }}>
          <button
            type="button"
            className="btn btn-ghost"
            disabled={page === 0}
            onClick={() => setPage((p) => Math.max(0, p - 1))}
          >
            ←
          </button>
          <span className="muted">
            {page + 1} / {Math.ceil(total / pageSize)}
          </span>
          <button
            type="button"
            className="btn btn-ghost"
            disabled={(page + 1) * pageSize >= total}
            onClick={() => setPage((p) => p + 1)}
          >
            →
          </button>
        </div>
      )}
    </div>
  )
}
