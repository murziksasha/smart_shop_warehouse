import { useCallback, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, downloadAuthed, formatDateTime, money, type Doc, DocTypeLabel } from '../api/client'
import { fetchPage } from '../api/paging'
import { DataTable, type DataColumn } from '../components/DataTable'
import { confirmDialog } from '../components/ConfirmDialog'
import { PageHeader } from '../components/PageHeader'
import { ErrorPanel } from '../components/ErrorPanel'
import { FilterBar } from '../components/FilterBar'
import { PrintPreviewModal } from '../components/PrintPreviewModal'
import { useDebounce } from '../hooks/useDebounce'
import { useToast } from '../store/toast'
import { useAuth } from '../store/auth'

export function DocumentsPage() {
  const toast = useToast()
  const canPost = useAuth((s) => s.hasPermission('documents.post'))
  const [params] = useSearchParams()
  const [items, setItems] = useState<Doc[]>([])
  const [type, setType] = useState<string>('')
  const [status, setStatus] = useState<string>(() => params.get('status') || '')
  const [q, setQ] = useState('')
  const debouncedQ = useDebounce(q, 350)
  const [highlightId, setHighlightId] = useState<string | null>(() => params.get('id'))
  const [page, setPage] = useState(0)
  const [total, setTotal] = useState(0)
  const pageSize = 40
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [detail, setDetail] = useState<Doc | null>(null)
  const [detailLoading, setDetailLoading] = useState(false)
  const [previewOpen, setPreviewOpen] = useState(false)
  const [previewText, setPreviewText] = useState('')
  const [previewDocId, setPreviewDocId] = useState<string | null>(null)

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const pageRes = await fetchPage<Doc>('/api/documents/page', {
        type: type || undefined,
        status: status || undefined,
        q: debouncedQ || undefined,
        skip: page * pageSize,
        take: pageSize,
      })
      setItems(pageRes.items)
      setTotal(pageRes.total)
    } catch (e) {
      // fallback legacy list
      try {
        const qs = type ? `?type=${type}&take=150` : '?take=150'
        const list = await api<Doc[]>(`/api/documents${qs}`)
        const term = debouncedQ.trim().toLowerCase()
        const filtered = term
          ? list.filter(
              (d) =>
                d.number.toLowerCase().includes(term) ||
                (d.partnerName || '').toLowerCase().includes(term) ||
                (d.relatedDocumentNumber || '').toLowerCase().includes(term),
            )
          : list
        setItems(filtered)
        setTotal(filtered.length)
      } catch (e2) {
        setError(e2 instanceof Error ? e2.message : e instanceof Error ? e.message : 'Помилка')
      }
    } finally {
      setLoading(false)
    }
  }, [type, status, page, debouncedQ])

  useEffect(() => {
    setPage(0)
  }, [type, status, debouncedQ])

  useEffect(() => {
    void load()
  }, [load])

  // Wave 39–40: ?status=0 & ?id= → open drawer
  useEffect(() => {
    const st = params.get('status')
    if (st !== null && st !== status) setStatus(st)
    const id = params.get('id')
    if (id) {
      setHighlightId(id)
      void openDetail(id)
    }
  }, [params]) // eslint-disable-line react-hooks/exhaustive-deps

  async function openDetail(id: string) {
    setDetailLoading(true)
    setHighlightId(id)
    try {
      // prefer full document (with lines)
      try {
        const doc = await api<Doc>(`/api/documents/${id}`)
        setDetail(doc)
      } catch {
        const sum = await api<Doc>(`/api/documents/${id}/summary`)
        setDetail(sum)
      }
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Документ не знайдено')
      setDetail(null)
    } finally {
      setDetailLoading(false)
    }
  }

  async function print(id: string) {
    try {
      const res = await api<{ sentToAgent: boolean; agentStatus?: string }>(`/api/print/receipt/${id}`, {
        method: 'POST',
      })
      if (res.sentToAgent) toast.success('Надіслано на друк')
      else toast.warning('Спул', res.agentStatus || 'agent offline')
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Помилка друку')
    }
  }

  /** Wave 44: server print preview before agent send. */
  async function openPrintPreview(id: string) {
    try {
      const res = await api<{ text?: string }>(`/api/print/receipt/${id}`)
      setPreviewText(res.text || '')
      setPreviewDocId(id)
      setPreviewOpen(true)
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Не вдалося сформувати превʼю')
    }
  }

  async function postDraft(d: Doc) {
    try {
      await api(`/api/documents/${d.id}/post`, { method: 'POST' })
      toast.success(`Проведено ${d.number}`)
      await load()
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function bulkPost() {
    const ids = [...selected]
    if (!ids.length) return
    const ok = await confirmDialog({
      title: `Провести ${ids.length} документ(ів)?`,
      body: 'Буде виконано проведення чернеток (до 50 за раз).',
      confirmLabel: 'Провести',
    })
    if (!ok) return
    try {
      const res = await api<{ posted: number; failed: number }>('/api/documents/bulk-post', {
        method: 'POST',
        body: JSON.stringify({ ids }),
      })
      toast.success(`Проведено: ${res.posted}`, res.failed ? `Помилок: ${res.failed}` : undefined)
      setSelected(new Set())
      await load()
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Помилка')
    }
  }

  /** Wave 45: bulk cancel / storno. */
  async function bulkCancel() {
    const ids = [...selected]
    if (!ids.length) return
    const ok = await confirmDialog({
      title: `Скасувати ${ids.length} документ(ів)?`,
      body: 'Сторно/скасування може відкотити залишки (до 50 за раз).',
      confirmLabel: 'Скасувати',
      danger: true,
    })
    if (!ok) return
    try {
      const res = await api<{ cancelled: number; failed: number }>('/api/documents/bulk-cancel', {
        method: 'POST',
        body: JSON.stringify({ ids, reason: 'Масове з UI' }),
      })
      toast.success(`Скасовано: ${res.cancelled}`, res.failed ? `Помилок: ${res.failed}` : undefined)
      setSelected(new Set())
      await load()
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Помилка')
    }
  }

  async function cancelDoc(d: Doc) {
    const ok = await confirmDialog({
      title: `Скасувати / сторно ${d.number}?`,
      body: 'Операція може відкотити залишки. Продовжити?',
      confirmLabel: 'Сторно',
      danger: true,
    })
    if (!ok) return
    try {
      await api(`/api/documents/${d.id}/cancel`, {
        method: 'POST',
        body: JSON.stringify({ reason: 'З UI' }),
      })
      toast.success(`Скасовано ${d.number}`)
      await load()
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Помилка')
    }
  }

  const columns = useMemo<DataColumn<Doc>[]>(
    () => [
      {
        id: 'type',
        label: 'Тип',
        sortValue: (d) => DocTypeLabel[d.type] || String(d.type),
        render: (d) => DocTypeLabel[d.type] || d.type,
      },
      {
        id: 'number',
        label: 'Номер',
        sortValue: (d) => d.number,
        render: (d) => (
          <button
            type="button"
            className="btn btn-ghost"
            data-testid="document-open"
            style={{
              fontWeight: 700,
              padding: '2px 6px',
              outline: highlightId === d.id ? '2px solid var(--accent)' : undefined,
              borderRadius: 4,
            }}
            onClick={() => void openDetail(d.id)}
          >
            {d.number}
          </button>
        ),
      },
      {
        id: 'date',
        label: 'Дата',
        sortValue: (d) => d.documentDate,
        render: (d) => formatDateTime(d.documentDate),
      },
      {
        id: 'partner',
        label: 'Партнер',
        sortValue: (d) => d.partnerName || '',
        render: (d) => d.partnerName || '—',
      },
      {
        id: 'sum',
        label: 'Сума',
        align: 'right',
        numeric: true,
        sortValue: (d) => d.totalAmount,
        render: (d) => <span className="money">{money(d.totalAmount)}</span>,
      },
      {
        id: 'status',
        label: 'Статус',
        sortValue: (d) => d.status,
        render: (d) => (
          <span className={d.status === 1 ? 'badge badge-ok' : 'badge badge-draft'}>
            {d.status === 1 ? 'Проведено' : d.status === 0 ? 'Чернетка' : String(d.status)}
          </span>
        ),
      },
      {
        id: 'actions',
        label: '',
        sortable: false,
        render: (d) => (
          <div className="toolbar" style={{ margin: 0, gap: 4 }}>
            <button type="button" className="btn btn-ghost" onClick={() => void print(d.id)}>
              Друк
            </button>
            {canPost && d.status === 0 && (
              <button type="button" className="btn btn-success" onClick={() => void postDraft(d)}>
                Провести
              </button>
            )}
            {canPost && (
              <button type="button" className="btn btn-ghost" onClick={() => void cancelDoc(d)}>
                Сторно
              </button>
            )}
          </div>
        ),
      },
    ],
    [canPost, highlightId],
  )

  return (
    <div data-testid="documents-page">
      <PageHeader
        title="Документи"
        subtitle="Журнал · server search · чернетки → провести"
        breadcrumbs={[{ label: 'Огляд', to: '/' }, { label: 'Документи' }]}
        actions={
          <button
            type="button"
            className="btn btn-ghost"
            data-testid="documents-export-csv"
            onClick={() => {
              const qs = new URLSearchParams()
              qs.set('take', '10000')
              if (type) qs.set('type', type)
              if (status) qs.set('status', status)
              if (debouncedQ) qs.set('q', debouncedQ)
              void downloadAuthed(`/api/documents/export?${qs}`, `documents-${Date.now()}.csv`)
            }}
          >
            CSV
          </button>
        }
      />
      {error && <ErrorPanel message={error} onRetry={() => void load()} />}

      <FilterBar
        search={{ value: q, onChange: setQ, placeholder: 'Пошук: номер, партнер, фіскал…' }}
        chips={[
          { id: 'all', label: 'Усі', active: !status, onClick: () => setStatus('') },
          { id: '0', label: 'Чернетки', active: status === '0', onClick: () => setStatus('0') },
          { id: '1', label: 'Проведені', active: status === '1', onClick: () => setStatus('1') },
        ]}
        onClear={() => {
          setQ('')
          setType('')
          setStatus('')
        }}
        extra={
          <>
            <select value={type} onChange={(e) => setType(e.target.value)}>
              <option value="">Усі типи</option>
              {Object.entries(DocTypeLabel).map(([k, v]) => (
                <option key={k} value={k}>
                  {v}
                </option>
              ))}
            </select>
            <button className="btn btn-ghost" type="button" onClick={() => void load()} disabled={loading}>
              Оновити
            </button>
          </>
        }
      />

      <DataTable
        rows={items}
        rowKey={(d) => d.id}
        storageKey="documents"
        loading={loading}
        emptyText="Документів ще немає"
        emptyHint="Створіть прихід, продаж або збережіть чернетку"
        maxHeight="min(65vh, 640px)"
        columns={columns}
        pageSize={pageSize}
        serverTotal={total}
        serverPage={page}
        onServerPageChange={setPage}
        selectedKeys={selected}
        onSelectedKeysChange={setSelected}
        bulkActions={
          <>
            {canPost && (
              <>
                <button
                  type="button"
                  className="btn btn-success"
                  data-testid="documents-bulk-post"
                  disabled={!selected.size}
                  onClick={() => void bulkPost()}
                >
                  Провести обрані
                </button>
                <button
                  type="button"
                  className="btn btn-ghost"
                  data-testid="documents-bulk-cancel"
                  disabled={!selected.size}
                  onClick={() => void bulkCancel()}
                >
                  Скасувати обрані
                </button>
              </>
            )}
            <button
              type="button"
              className="btn btn-ghost"
              data-testid="documents-bulk-print"
              disabled={!selected.size}
              onClick={async () => {
                const ids = [...selected].slice(0, 20)
                if (!ids.length) return
                try {
                  const res = await api<{ printed: number; failed: number }>('/api/print/receipts/bulk', {
                    method: 'POST',
                    body: JSON.stringify({ documentIds: ids }),
                  })
                  toast.success(`Друк: ${res.printed}`, res.failed ? `Помилок: ${res.failed}` : undefined)
                } catch (e) {
                  toast.error(e instanceof Error ? e.message : 'Помилка друку')
                }
              }}
            >
              Друк обраних
            </button>
          </>
        }
      />

      {(detail || detailLoading) && (
        <div
          className="pos-modal"
          data-testid="document-drawer"
          role="dialog"
          aria-modal="true"
          style={{
            position: 'fixed',
            inset: 0,
            background: 'rgba(0,0,0,0.45)',
            zIndex: 80,
            display: 'flex',
            justifyContent: 'flex-end',
          }}
          onClick={() => setDetail(null)}
        >
          <div
            className="card"
            style={{
              width: 'min(480px, 100%)',
              height: '100%',
              margin: 0,
              borderRadius: 0,
              overflow: 'auto',
              padding: 16,
            }}
            onClick={(e) => e.stopPropagation()}
          >
            {detailLoading && !detail ? (
              <p className="muted">Завантаження…</p>
            ) : detail ? (
              <>
                <div className="toolbar" style={{ justifyContent: 'space-between' }}>
                  <div>
                    <h2 style={{ margin: 0 }}>{detail.number}</h2>
                    <p className="muted" style={{ margin: '4px 0 0' }}>
                      {DocTypeLabel[detail.type] || detail.type} ·{' '}
                      {detail.status === 1 ? 'Проведено' : detail.status === 0 ? 'Чернетка' : detail.status}
                    </p>
                  </div>
                  <button type="button" className="btn btn-ghost" onClick={() => setDetail(null)}>
                    Закрити
                  </button>
                </div>
                <div className="muted" style={{ fontSize: '0.9rem', marginTop: 8 }}>
                  {formatDateTime(detail.documentDate)}
                  {detail.partnerName ? ` · ${detail.partnerName}` : ''}
                  {detail.warehouseName ? ` · ${detail.warehouseName}` : ''}
                </div>
                <div style={{ fontSize: '1.4rem', fontWeight: 700, margin: '12px 0' }} className="money">
                  {money(detail.totalAmount)}
                </div>
                {detail.fiscalFiscalNumber && (
                  <p className="muted">Фіскал № {detail.fiscalFiscalNumber}</p>
                )}
                {detail.comment && <p className="muted">{detail.comment}</p>}
                <table style={{ width: '100%', fontSize: '0.9rem' }}>
                  <thead>
                    <tr>
                      <th align="left">Товар</th>
                      <th align="right">К-сть</th>
                      <th align="right">Ціна</th>
                      <th align="right">Сума</th>
                    </tr>
                  </thead>
                  <tbody>
                    {(detail.lines || []).map((l) => (
                      <tr key={l.id || l.productId}>
                        <td>
                          {l.productName}
                          {l.barcode && (
                            <div className="muted" style={{ fontSize: '0.75rem' }}>
                              {l.barcode}
                            </div>
                          )}
                        </td>
                        <td align="right" className="money">
                          {l.quantity}
                        </td>
                        <td align="right" className="money">
                          {l.price.toFixed(2)}
                        </td>
                        <td align="right" className="money">
                          {(l.amount ?? l.price * l.quantity).toFixed(2)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
                <div className="toolbar" style={{ marginTop: 16 }}>
                  <button
                    type="button"
                    className="btn btn-ghost"
                    data-testid="document-print-preview"
                    onClick={() => void openPrintPreview(detail.id)}
                  >
                    Перегляд
                  </button>
                  <button type="button" className="btn btn-ghost" onClick={() => void print(detail.id)}>
                    Друк
                  </button>
                  {canPost && (
                    <button
                      type="button"
                      className="btn btn-ghost"
                      data-testid="document-clone"
                      onClick={async () => {
                        try {
                          const copy = await api<Doc>(`/api/documents/${detail.id}/clone`, {
                            method: 'POST',
                            body: JSON.stringify({ postImmediately: false }),
                          })
                          toast.success(`Копія ${copy.number}`)
                          await load()
                          void openDetail(copy.id)
                        } catch (e) {
                          toast.error(e instanceof Error ? e.message : 'Помилка копії')
                        }
                      }}
                    >
                      Копія
                    </button>
                  )}
                  {canPost && detail.status === 0 && (
                    <button
                      type="button"
                      className="btn btn-success"
                      onClick={async () => {
                        await postDraft(detail)
                        setDetail(null)
                      }}
                    >
                      Провести
                    </button>
                  )}
                </div>
              </>
            ) : null}
          </div>
        </div>
      )}

      <PrintPreviewModal
        open={previewOpen}
        onClose={() => setPreviewOpen(false)}
        title="Перегляд документа"
        content={previewText}
        contentType="text"
        onPrint={
          previewDocId
            ? async () => {
                await print(previewDocId)
                setPreviewOpen(false)
              }
            : undefined
        }
      />
    </div>
  )
}
