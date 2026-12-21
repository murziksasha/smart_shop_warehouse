import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, type Partner } from '../api/client'
import { confirmDialog } from '../components/ConfirmDialog'
import { DataTable, type DataColumn } from '../components/DataTable'
import { InlineEditCell } from '../components/InlineEditCell'
import { PageHeader } from '../components/PageHeader'
import { ErrorPanel } from '../components/ErrorPanel'
import { FilterBar } from '../components/FilterBar'
import { fetchPage } from '../api/paging'
import { useDebounce } from '../hooks/useDebounce'
import { useToast } from '../store/toast'
import { useAuth } from '../store/auth'

const kindLabel: Record<number, string> = {
  1: 'Клієнт',
  2: 'Постачальник',
  3: 'Обидва',
}

export function PartnersPage() {
  const toast = useToast()
  const canEdit = useAuth((s) => s.hasPermission('partners.edit'))
  const [params] = useSearchParams()
  const [items, setItems] = useState<Partner[]>([])
  const [q, setQ] = useState('')
  const debouncedQ = useDebounce(q, 350)
  const [kindFilter, setKindFilter] = useState<string>('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [show, setShow] = useState(false)
  const [page, setPage] = useState(0)
  const [total, setTotal] = useState(0)
  const pageSize = 50
  const [highlightId, setHighlightId] = useState<string | null>(() => params.get('id'))
  const [form, setForm] = useState({
    name: '',
    kind: 1,
    phone: '',
    email: '',
    discountCardCode: '',
    discountPercent: 0,
    address: '',
  })

  // Wave 42: deep-link /partners?id=
  useEffect(() => {
    const id = params.get('id')
    if (!id) return
    setHighlightId(id)
    void api<Partner>(`/api/partners/${id}`)
      .then((p) => {
        setQ(p.name)
        toast.info('Партнер з посилання', p.name)
      })
      .catch(() => {
        // list by id not found — still highlight if present on page
      })
  }, [params, toast])

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const res = await fetchPage<Partner>('/api/partners/page', {
        q: debouncedQ || undefined,
        kind: kindFilter || undefined,
        skip: page * pageSize,
        take: pageSize,
      })
      setItems(res.items)
      setTotal(res.total)
    } catch {
      try {
        const qs = new URLSearchParams()
        if (debouncedQ) qs.set('q', debouncedQ)
        if (kindFilter) qs.set('kind', kindFilter)
        const list = await api<Partner[]>(`/api/partners?${qs}`)
        setItems(list)
        setTotal(list.length)
      } catch (e) {
        setError(e instanceof Error ? e.message : 'Помилка')
      }
    } finally {
      setLoading(false)
    }
  }, [debouncedQ, kindFilter, page])

  useEffect(() => {
    setPage(0)
  }, [debouncedQ, kindFilter])

  useEffect(() => {
    void load()
  }, [load])

  async function patch(id: string, body: Record<string, unknown>) {
    const updated = await api<Partner>(`/api/partners/${id}`, {
      method: 'PATCH',
      body: JSON.stringify(body),
    })
    setItems((prev) => prev.map((x) => (x.id === id ? updated : x)))
    return updated
  }

  async function create(e: FormEvent) {
    e.preventDefault()
    setError('')
    try {
      await api('/api/partners', {
        method: 'POST',
        body: JSON.stringify({
          name: form.name,
          kind: form.kind,
          phone: form.phone || null,
          email: form.email || null,
          address: form.address || null,
          discountCardCode: form.discountCardCode || null,
          discountPercent: form.discountPercent,
          notes: null,
        }),
      })
      setShow(false)
      setForm({ name: '', kind: 1, phone: '', email: '', discountCardCode: '', discountPercent: 0, address: '' })
      toast.success('Партнера створено')
      await load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  const kindOptions = useMemo(
    () => [
      { value: '1', label: 'Клієнт' },
      { value: '2', label: 'Постачальник' },
      { value: '3', label: 'Обидва' },
    ],
    [],
  )

  const columns = useMemo<DataColumn<Partner>[]>(
    () => [
      {
        id: 'name',
        label: 'Назва',
        sortValue: (p) => p.name,
        render: (p) => (
          <span style={highlightId === p.id ? { outline: '2px solid var(--accent)', borderRadius: 4 } : undefined}>
            <InlineEditCell
              value={p.name}
              disabled={!canEdit}
              onSave={async (name) => {
                await patch(p.id, { name })
                toast.success('Збережено')
              }}
            />
          </span>
        ),
      },
      {
        id: 'kind',
        label: 'Тип',
        sortValue: (p) => p.kind,
        render: (p) => (
          <InlineEditCell
            kind="select"
            value={String(p.kind)}
            display={kindLabel[p.kind] || String(p.kind)}
            options={kindOptions}
            disabled={!canEdit}
            onSave={async (v) => {
              await patch(p.id, { kind: Number(v) })
            }}
          />
        ),
      },
      {
        id: 'phone',
        label: 'Телефон',
        sortValue: (p) => p.phone || '',
        render: (p) => (
          <InlineEditCell
            value={p.phone || ''}
            display={p.phone || '—'}
            disabled={!canEdit}
            onSave={async (phone) => {
              await patch(p.id, { phone })
            }}
          />
        ),
      },
      {
        id: 'email',
        label: 'Email',
        defaultVisible: false,
        sortValue: (p) => p.email || '',
        render: (p) => (
          <InlineEditCell
            value={p.email || ''}
            display={p.email || '—'}
            disabled={!canEdit}
            onSave={async (email) => {
              await patch(p.id, { email })
            }}
          />
        ),
      },
      {
        id: 'card',
        label: 'Картка',
        sortValue: (p) => p.discountCardCode || '',
        render: (p) => (
          <InlineEditCell
            value={p.discountCardCode || ''}
            display={p.discountCardCode || '—'}
            disabled={!canEdit}
            onSave={async (discountCardCode) => {
              await patch(p.id, { discountCardCode })
            }}
          />
        ),
      },
      {
        id: 'discount',
        label: 'Знижка %',
        align: 'right',
        sortValue: (p) => p.discountPercent,
        render: (p) => (
          <InlineEditCell
            kind="number"
            value={p.discountPercent}
            min={0}
            step="0.1"
            disabled={!canEdit}
            onSave={async (discountPercent) => {
              await patch(p.id, { discountPercent })
            }}
          />
        ),
      },
      {
        id: 'bonus',
        label: 'Бонуси',
        align: 'right',
        sortValue: (p) => p.bonusBalance,
        render: (p) => p.bonusBalance.toFixed(2),
      },
    ],
    [canEdit, kindOptions, toast, highlightId],
  )

  return (
    <div data-testid="partners-page">
      <PageHeader
        title="Партнери"
        subtitle={
          canEdit
            ? 'Клієнти, постачальники · клік по комірці — редагування'
            : 'Клієнти, постачальники, дисконтні картки'
        }
        breadcrumbs={[{ label: 'Огляд', to: '/' }, { label: 'Партнери' }]}
      />
      {error && <ErrorPanel message={error} onRetry={() => void load()} />}

      <FilterBar
        search={{ value: q, onChange: setQ, placeholder: 'Пошук…', testId: 'partners-search' }}
        chips={[
          { id: 'all', label: 'Усі', active: !kindFilter, onClick: () => setKindFilter('') },
          { id: '1', label: 'Клієнти', active: kindFilter === '1', onClick: () => setKindFilter('1') },
          { id: '2', label: 'Постачальники', active: kindFilter === '2', onClick: () => setKindFilter('2') },
          { id: '3', label: 'Обидва', active: kindFilter === '3', onClick: () => setKindFilter('3') },
        ]}
        onClear={() => {
          setQ('')
          setKindFilter('')
        }}
        extra={
          <button className="btn btn-ghost" type="button" onClick={() => void load()} disabled={loading}>
            Оновити
          </button>
        }
      />

      <div className="toolbar">
        {canEdit && (
          <>
            <button className="btn btn-primary" type="button" onClick={() => setShow((v) => !v)}>
              {show ? 'Сховати' : 'Новий партнер'}
            </button>
            <input
              type="file"
              accept=".xlsx,.csv,.txt"
              id="partners-import"
              data-testid="partners-import-input"
              style={{ display: 'none' }}
              onChange={async (e) => {
                const file = e.target.files?.[0]
                e.target.value = ''
                if (!file) return
                try {
                  const token = localStorage.getItem('sft_token') || ''
                  const fd = new FormData()
                  fd.append('file', file)
                  const dry = await fetch(`/api/import-export/partners.xlsx?dryRun=true`, {
                    method: 'POST',
                    headers: token ? { Authorization: `Bearer ${token}` } : {},
                    body: fd,
                  })
                  if (!dry.ok) {
                    const err = await dry.json().catch(() => ({}))
                    throw new Error(err.message || dry.statusText)
                  }
                  const preview = await dry.json()
                  const ok = await confirmDialog({
                    title: 'Імпорт партнерів',
                    body: `Створити: ${preview.created}, оновити: ${preview.updated}, пропуск: ${preview.skipped}. Застосувати?`,
                    confirmLabel: 'Імпортувати',
                  })
                  if (!ok) return
                  const fd2 = new FormData()
                  fd2.append('file', file)
                  const apply = await fetch(`/api/import-export/partners.xlsx?dryRun=false`, {
                    method: 'POST',
                    headers: token ? { Authorization: `Bearer ${token}` } : {},
                    body: fd2,
                  })
                  if (!apply.ok) {
                    const err = await apply.json().catch(() => ({}))
                    throw new Error(err.message || apply.statusText)
                  }
                  const res = await apply.json()
                  toast.success(`Партнери: +${res.created} / ~${res.updated}`)
                  await load()
                } catch (err) {
                  toast.error(err instanceof Error ? err.message : 'Імпорт не вдався')
                }
              }}
            />
            <button
              className="btn btn-ghost"
              type="button"
              data-testid="partners-import"
              onClick={() => document.getElementById('partners-import')?.click()}
            >
              Імпорт Excel
            </button>
          </>
        )}
        <button
          className="btn btn-ghost"
          type="button"
          data-testid="partners-export-xlsx"
          onClick={async () => {
            try {
              toast.info('Експорт партнерів…')
              const res = await api<{
                items: Partner[]
                total: number
                truncated?: boolean
              }>(
                `/api/partners/export-all?q=${encodeURIComponent(debouncedQ)}&kind=${kindFilter || ''}&max=20000`,
              )
              const rows: (string | number)[][] = [
                [
                  'Name',
                  'Kind',
                  'Phone',
                  'Email',
                  'DiscountCardCode',
                  'DiscountPercent',
                  'BonusBalance',
                  'Address',
                ],
                ...res.items.map((p) => [
                  p.name,
                  p.kind,
                  p.phone || '',
                  p.email || '',
                  p.discountCardCode || '',
                  p.discountPercent,
                  p.bonusBalance,
                  p.address || '',
                ]),
              ]
              const { downloadXlsx } = await import('../lib/exportExcel')
              downloadXlsx(`partners-${Date.now()}`, 'partners', rows)
              toast.success(
                `Excel: ${res.items.length} партнерів`,
                res.truncated ? `обрізано з ${res.total}` : undefined,
              )
            } catch (e) {
              toast.error(e instanceof Error ? e.message : 'Експорт не вдався')
            }
          }}
        >
          Excel (усі)
        </button>
      </div>

      {show && canEdit && (
        <form className="card" onSubmit={create} style={{ marginBottom: '1rem' }}>
          <div className="grid-2">
            <input
              required
              placeholder="Назва *"
              value={form.name}
              onChange={(e) => setForm({ ...form, name: e.target.value })}
            />
            <select value={form.kind} onChange={(e) => setForm({ ...form, kind: Number(e.target.value) })}>
              <option value={1}>Клієнт</option>
              <option value={2}>Постачальник</option>
              <option value={3}>Обидва</option>
            </select>
            <input placeholder="Телефон" value={form.phone} onChange={(e) => setForm({ ...form, phone: e.target.value })} />
            <input placeholder="Email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
            <input
              placeholder="Дисконт-картка"
              value={form.discountCardCode}
              onChange={(e) => setForm({ ...form, discountCardCode: e.target.value })}
            />
            <input
              type="number"
              placeholder="% знижки"
              value={form.discountPercent}
              onChange={(e) => setForm({ ...form, discountPercent: Number(e.target.value) })}
            />
            <input
              placeholder="Адреса"
              value={form.address}
              onChange={(e) => setForm({ ...form, address: e.target.value })}
              style={{ gridColumn: '1 / -1' }}
            />
          </div>
          <button className="btn btn-success" type="submit" style={{ marginTop: '0.75rem' }}>
            Зберегти
          </button>
        </form>
      )}

      <DataTable
        rows={items}
        rowKey={(p) => p.id}
        storageKey="partners"
        loading={loading}
        emptyText="Партнерів не знайдено"
        emptyHint="Додайте клієнта або постачальника"
        maxHeight="min(60vh, 560px)"
        columns={columns}
        pageSize={pageSize}
        serverTotal={total}
        serverPage={page}
        onServerPageChange={setPage}
      />
    </div>
  )
}
