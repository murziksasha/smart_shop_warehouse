import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { fetchPage } from '../api/paging'
import { downloadAuthed } from '../api/client'
import { DataTable, type DataColumn } from '../components/DataTable'
import { PageHeader } from '../components/PageHeader'
import { ErrorPanel } from '../components/ErrorPanel'
import { FilterBar } from '../components/FilterBar'
import { useDebounce } from '../hooks/useDebounce'

function entityLink(entityType?: string, entityId?: string): string | null {
  if (!entityType || !entityId) return null
  const t = entityType.toLowerCase()
  if (t === 'product') return `/products?id=${entityId}`
  if (t === 'document') return `/documents?id=${entityId}`
  if (t === 'user') return `/settings?tab=users`
  if (t === 'partner') return `/partners?id=${entityId}`
  return null
}

type AuditRow = {
  id: string
  userId?: string
  action: string
  entityType?: string
  entityId?: string
  details?: string
  createdAt: string
}

export function AuditPage() {
  const [items, setItems] = useState<AuditRow[]>([])
  const [q, setQ] = useState('')
  const debouncedQ = useDebounce(q, 350)
  const [action, setAction] = useState('')
  const [entityType, setEntityType] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [page, setPage] = useState(0)
  const [total, setTotal] = useState(0)
  const pageSize = 50
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const res = await fetchPage<AuditRow>('/api/audit/page', {
        q: debouncedQ || undefined,
        action: action || undefined,
        entityType: entityType || undefined,
        from: from || undefined,
        to: to || undefined,
        skip: page * pageSize,
        take: pageSize,
      })
      setItems(res.items)
      setTotal(res.total)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка')
    } finally {
      setLoading(false)
    }
  }, [debouncedQ, action, entityType, from, to, page])

  useEffect(() => {
    setPage(0)
  }, [debouncedQ, action, entityType, from, to])

  useEffect(() => {
    void load()
  }, [load])

  function exportUrl() {
    const qs = new URLSearchParams()
    qs.set('take', '10000')
    if (debouncedQ) qs.set('q', debouncedQ)
    if (action) qs.set('action', action)
    if (entityType) qs.set('entityType', entityType)
    if (from) qs.set('from', from)
    if (to) qs.set('to', to)
    return `/api/audit/export?${qs}`
  }

  const columns = useMemo<DataColumn<AuditRow>[]>(
    () => [
      {
        id: 'time',
        label: 'Час',
        sortValue: (r) => r.createdAt,
        render: (r) => new Date(r.createdAt).toLocaleString('uk-UA'),
      },
      {
        id: 'action',
        label: 'Дія',
        sortValue: (r) => r.action,
        render: (r) => <code>{r.action}</code>,
      },
      {
        id: 'entity',
        label: 'Сутність',
        sortValue: (r) => r.entityType || '',
        render: (r) => {
          const href = entityLink(r.entityType, r.entityId)
          return (
            <span>
              {href ? (
                <Link to={href} data-testid="audit-entity-link">
                  {r.entityType}
                </Link>
              ) : (
                r.entityType || '—'
              )}
              {r.entityId ? (
                <span className="muted" style={{ marginLeft: 6, fontSize: '0.8rem' }}>
                  {r.entityId.slice(0, 8)}…
                </span>
              ) : null}
            </span>
          )
        },
      },
      {
        id: 'details',
        label: 'Деталі',
        sortable: false,
        render: (r) => <span className="muted">{r.details || '—'}</span>,
      },
      {
        id: 'user',
        label: 'User',
        defaultVisible: false,
        sortValue: (r) => r.userId || '',
        render: (r) => r.userId?.slice(0, 8) || '—',
      },
    ],
    [],
  )

  return (
    <div data-testid="audit-page">
      <PageHeader
        title="Журнал аудиту"
        subtitle="Дії користувачів · server page · CSV"
        breadcrumbs={[{ label: 'Огляд', to: '/' }, { label: 'Аудит' }]}
        actions={
          <button
            type="button"
            className="btn btn-ghost"
            data-testid="audit-export-csv"
            onClick={() => void downloadAuthed(exportUrl(), `audit-${Date.now()}.csv`)}
          >
            CSV
          </button>
        }
      />
      {error && <ErrorPanel message={error} onRetry={() => void load()} />}
      <FilterBar
        search={{ value: q, onChange: setQ, placeholder: 'Пошук: дія, сутність, деталі…' }}
        onClear={() => {
          setQ('')
          setAction('')
          setEntityType('')
          setFrom('')
          setTo('')
        }}
        extra={
          <>
            <input
              placeholder="action="
              value={action}
              onChange={(e) => setAction(e.target.value)}
              style={{ maxWidth: 140 }}
              data-testid="audit-action-filter"
            />
            <input
              placeholder="entityType="
              value={entityType}
              onChange={(e) => setEntityType(e.target.value)}
              style={{ maxWidth: 130 }}
              data-testid="audit-entity-filter"
            />
            <input
              type="date"
              value={from}
              onChange={(e) => setFrom(e.target.value)}
              data-testid="audit-from"
              title="Від"
            />
            <input
              type="date"
              value={to}
              onChange={(e) => setTo(e.target.value)}
              data-testid="audit-to"
              title="До"
            />
            <button type="button" className="btn btn-ghost" onClick={() => void load()} disabled={loading}>
              Оновити
            </button>
          </>
        }
      />
      <DataTable
        rows={items}
        rowKey={(r) => r.id}
        storageKey="audit-v1"
        loading={loading}
        emptyText="Записів немає"
        emptyHint="Дії з’являться після роботи в системі"
        maxHeight="min(65vh, 640px)"
        columns={columns}
        pageSize={pageSize}
        serverTotal={total}
        serverPage={page}
        onServerPageChange={setPage}
      />
    </div>
  )
}
