import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, downloadAuthed, type Product } from '../api/client'
import { DataTable, type DataColumn } from '../components/DataTable'
import { confirmDialog } from '../components/ConfirmDialog'
import { InlineEditCell } from '../components/InlineEditCell'
import { PageHeader } from '../components/PageHeader'
import { PrintPreviewModal } from '../components/PrintPreviewModal'
import { ErrorPanel } from '../components/ErrorPanel'
import { FilterBar } from '../components/FilterBar'
import { fetchPage } from '../api/paging'
import { loadViews, removeView, saveView, type SavedView } from '../lib/savedViews'
import { track } from '../lib/telemetry'
import { useDebounce } from '../hooks/useDebounce'
import { useToast } from '../store/toast'
import { useAuth } from '../store/auth'
import { setRealtimeHandlers, startRealtime } from '../realtime/hub'

type ProductType = { id: string; name: string }

export function ProductsPage() {
  const toast = useToast()
  const canEdit = useAuth((s) => s.hasPermission('products.edit'))
  const [params] = useSearchParams()
  const [items, setItems] = useState<Product[]>([])
  const [types, setTypes] = useState<ProductType[]>([])
  const [q, setQ] = useState('')
  const debouncedQ = useDebounce(q, 350)
  const [highlightId, setHighlightId] = useState<string | null>(() => params.get('id'))
  const [labelCopies, setLabelCopies] = useState(1)
  const [labelPreviewText, setLabelPreviewText] = useState('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [showForm, setShowForm] = useState(false)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [labelPreview, setLabelPreview] = useState(false)
  const [newType, setNewType] = useState('')
  const [page, setPage] = useState(0)
  const [total, setTotal] = useState(0)
  const [views, setViews] = useState<SavedView[]>(() => loadViews('products'))
  const pageSize = 50
  const [form, setForm] = useState({
    name: '',
    article: '',
    barcode: '',
    unit: 'шт',
    purchasePrice: 0,
    retailPrice: 0,
    productTypeId: '',
  })
  const [historyOpen, setHistoryOpen] = useState(false)
  const [historyProduct, setHistoryProduct] = useState<Product | null>(null)
  const [priceHist, setPriceHist] = useState<
    { changedAt: string; oldRetail: number; newRetail: number; oldPurchase: number; newPurchase: number; source?: string }[]
  >([])
  const [salesHist, setSalesHist] = useState<{
    items: { number: string; date: string; quantity: number; price: number; amount: number }[]
    totalQty: number
    totalRevenue: number
  } | null>(null)
  const [historyLoading, setHistoryLoading] = useState(false)
  const [barcodeHint, setBarcodeHint] = useState('')

  const load = useCallback(async (search = debouncedQ, pageIdx = page) => {
    setLoading(true)
    setError('')
    try {
      const [p, t] = await Promise.all([
        fetchPage<Product>('/api/products/page', {
          q: search || undefined,
          skip: pageIdx * pageSize,
          take: pageSize,
        }),
        api<ProductType[]>('/api/products/types'),
      ])
      setItems(p.items)
      setTotal(p.total)
      setTypes(t)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка завантаження')
    } finally {
      setLoading(false)
    }
  }, [debouncedQ, page])

  useEffect(() => {
    setPage(0)
  }, [debouncedQ])

  useEffect(() => {
    void load(debouncedQ, page)
  }, [load, debouncedQ, page])

  // Wave 39–41: deep-link /products?id= · ?labels=1 scroll to toolbar
  useEffect(() => {
    const id = params.get('id')
    if (!id) return
    setHighlightId(id)
    void api<Product>(`/api/products/${id}`)
      .then((p) => {
        setQ(p.barcode || p.article || p.name)
        toast.info('Товар з посилання', p.name)
      })
      .catch(() => {})
  }, [params, toast])

  useEffect(() => {
    if (params.get('labels') !== '1') return
    const t = window.setTimeout(() => {
      document.querySelector('[data-testid="labels-preview"]')?.scrollIntoView({ behavior: 'smooth', block: 'center' })
      toast.info('Етикетки', 'Оберіть товари та кількість копій')
    }, 300)
    return () => window.clearTimeout(t)
  }, [params, toast])

  // Live product updates from other tabs / users
  useEffect(() => {
    setRealtimeHandlers({
      onProductChanged: (p) => {
        if (p.action === 'created' || p.action === 'archived') {
          void load()
          return
        }
        void api<Product>(`/api/products/${p.productId}`)
          .then((updated) => {
            setItems((prev) => {
              const i = prev.findIndex((x) => x.id === updated.id)
              if (i < 0) return prev
              const copy = [...prev]
              copy[i] = updated
              return copy
            })
          })
          .catch(() => void load())
      },
    })
    void startRealtime()
  }, [load])

  async function patchProduct(id: string, body: Record<string, unknown>) {
    const updated = await api<Product>(`/api/products/${id}`, {
      method: 'PATCH',
      body: JSON.stringify(body),
    })
    setItems((prev) => prev.map((x) => (x.id === id ? updated : x)))
    return updated
  }

  async function onCreate(e: FormEvent) {
    e.preventDefault()
    setError('')
    try {
      if (form.barcode.trim()) {
        const chk = await api<{ available: boolean; existingName?: string }>(
          `/api/products/barcode-check?code=${encodeURIComponent(form.barcode.trim())}`,
        )
        if (!chk.available) {
          setError(`Штрихкод уже зайнятий: ${chk.existingName || 'інший товар'}`)
          return
        }
      }
      await api('/api/products', {
        method: 'POST',
        body: JSON.stringify({
          name: form.name,
          article: form.article || null,
          barcode: form.barcode || null,
          unit: form.unit,
          purchasePrice: Number(form.purchasePrice),
          retailPrice: Number(form.retailPrice),
          productTypeId: form.productTypeId || null,
        }),
      })
      setShowForm(false)
      setForm({ name: '', article: '', barcode: '', unit: 'шт', purchasePrice: 0, retailPrice: 0, productTypeId: '' })
      setBarcodeHint('')
      toast.success('Товар створено')
      await load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  async function checkBarcode() {
    const code = form.barcode.trim()
    if (!code) {
      setBarcodeHint('')
      return
    }
    try {
      const chk = await api<{ available: boolean; existingName?: string }>(
        `/api/products/barcode-check?code=${encodeURIComponent(code)}`,
      )
      setBarcodeHint(chk.available ? '✓ Вільний' : `✗ Зайнятий: ${chk.existingName || 'так'}`)
    } catch {
      setBarcodeHint('')
    }
  }

  async function addType() {
    if (!newType.trim()) return
    try {
      await api('/api/products/types', { method: 'POST', body: JSON.stringify({ name: newType.trim() }) })
      setNewType('')
      setTypes(await api('/api/products/types'))
      toast.success('Вид додано')
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Помилка')
    }
  }

  function toggle(id: string) {
    setSelected((prev) => {
      const n = new Set(prev)
      if (n.has(id)) n.delete(id)
      else n.add(id)
      return n
    })
  }

  async function printLabels(zpl = false, downloadOnly = false) {
    setError('')
    try {
      const ids = selected.size ? [...selected] : items.slice(0, 20).map((p) => p.id)
      const copies = Math.min(20, Math.max(1, labelCopies || 1))
      if (zpl) {
        const res = await api<{
          sentToAgent: boolean
          agentStatus?: string
          count?: number
          zpl?: string
        }>('/api/print/labels/zpl', {
          method: 'POST',
          body: JSON.stringify({ productIds: ids, copies, downloadOnly }),
        })
        if (downloadOnly && res.zpl) {
          const blob = new Blob([res.zpl], { type: 'text/plain' })
          const url = URL.createObjectURL(blob)
          const a = document.createElement('a')
          a.href = url
          a.download = `labels-${Date.now()}.zpl`
          a.click()
          URL.revokeObjectURL(url)
          toast.success('ZPL файл збережено', `${res.count ?? ids.length} етикеток`)
          return
        }
        if (res.sentToAgent) toast.success('ZPL етикетки відправлено', `${res.count ?? ids.length} шт.`)
        else toast.warning('ZPL у спул', res.agentStatus || 'agent offline')
      } else {
        const res = await api<{ sentToAgent: boolean; agentStatus?: string; count?: number }>(
          '/api/print/labels',
          {
            method: 'POST',
            body: JSON.stringify({ productIds: ids, copies }),
          },
        )
        if (res.sentToAgent) toast.success('Етикетки відправлено', `${res.count ?? ids.length * copies} шт.`)
        else toast.warning('Етикетки у спул', res.agentStatus || 'agent offline')
      }
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка друку')
    }
  }

  async function previewLabels() {
    try {
      const ids = selected.size ? [...selected] : items.slice(0, 12).map((p) => p.id)
      const res = await api<{ preview?: string; count?: number }>('/api/print/labels/preview', {
        method: 'POST',
        body: JSON.stringify({ productIds: ids, copies: labelCopies }),
      })
      setLabelPreviewText(res.preview || '')
      setLabelPreview(true)
      toast.info(`Перегляд: ${res.count ?? ids.length} етикеток`)
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Прев’ю не вдалось')
    }
  }

  async function genBarcode() {
    try {
      const res = await api<{ barcode: string }>('/api/products/generate-barcode', {
        method: 'POST',
        body: JSON.stringify({ prefix: '200' }),
      })
      setForm((f) => ({ ...f, barcode: res.barcode }))
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка штрихкоду')
    }
  }

  async function duplicateProduct(id: string) {
    try {
      const p = await api<Product>(`/api/products/${id}/duplicate`, { method: 'POST' })
      toast.success('Копію створено', p.name)
      await load()
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Дубль не вдався')
    }
  }

  async function bulkMarkup(percent: number) {
    if (!selected.size) {
      toast.warning('Оберіть товари для масової переоцінки')
      return
    }
    const ok = await confirmDialog({
      title: `Підняти роздріб на +${percent}%?`,
      body: `Буде змінено ${selected.size} товар(ів).`,
      confirmLabel: `+${percent}%`,
    })
    if (!ok) return
    setError('')
    try {
      const res = await api<{ updated: number }>('/api/products/bulk-reprice', {
        method: 'POST',
        body: JSON.stringify({
          percentMarkup: percent,
          items: [...selected].map((id) => ({ productId: id })),
        }),
      })
      toast.success(`Оновлено цін: ${res.updated}`, `+${percent}%`)
      await load()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка переоцінки')
    }
  }

  const typeOptions = useMemo(
    () => [{ value: '', label: '—' }, ...types.map((t) => ({ value: t.id, label: t.name }))],
    [types],
  )

  const productColumns = useMemo<DataColumn<Product>[]>(
    () => [
      {
        id: 'sel',
        label: '✓',
        sortable: false,
        width: 40,
        render: (p) => (
          <input type="checkbox" checked={selected.has(p.id)} onChange={() => toggle(p.id)} />
        ),
      },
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
                await patchProduct(p.id, { name })
                toast.success('Назву оновлено')
              }}
            />
          </span>
        ),
      },
      {
        id: 'article',
        label: 'Артикул',
        sortValue: (p) => p.article || '',
        render: (p) => (
          <InlineEditCell
            value={p.article || ''}
            display={p.article || '—'}
            disabled={!canEdit}
            placeholder="артикул"
            onSave={async (article) => {
              await patchProduct(p.id, { article })
            }}
          />
        ),
      },
      {
        id: 'barcode',
        label: 'Штрихкод',
        sortValue: (p) => p.barcode || '',
        render: (p) => (
          <InlineEditCell
            value={p.barcode || ''}
            display={p.barcode || '—'}
            disabled={!canEdit}
            className="mono"
            onSave={async (barcode) => {
              await patchProduct(p.id, { barcode })
            }}
          />
        ),
      },
      {
        id: 'purchase',
        label: 'Закуп',
        align: 'right',
        sortValue: (p) => p.purchasePrice,
        render: (p) => (
          <InlineEditCell
            kind="number"
            value={p.purchasePrice}
            min={0}
            disabled={!canEdit}
            onSave={async (purchasePrice) => {
              await patchProduct(p.id, { purchasePrice })
              toast.success('Закуп оновлено')
            }}
          />
        ),
      },
      {
        id: 'retail',
        label: 'Роздріб',
        align: 'right',
        sortValue: (p) => p.retailPrice,
        render: (p) => (
          <InlineEditCell
            kind="number"
            value={p.retailPrice}
            min={0}
            disabled={!canEdit}
            onSave={async (retailPrice) => {
              await patchProduct(p.id, { retailPrice })
              toast.success('Роздріб оновлено')
            }}
          />
        ),
      },
      {
        id: 'type',
        label: 'Вид',
        sortValue: (p) => p.productTypeName || '',
        render: (p) => (
          <InlineEditCell
            kind="select"
            value={p.productTypeId || ''}
            display={p.productTypeName || '—'}
            options={typeOptions}
            disabled={!canEdit}
            onSave={async (v) => {
              if (!v) await patchProduct(p.id, { clearProductType: true })
              else await patchProduct(p.id, { productTypeId: v })
            }}
          />
        ),
      },
      {
        id: 'unit',
        label: 'Од.',
        defaultVisible: false,
        sortValue: (p) => p.unit || '',
        render: (p) => (
          <InlineEditCell
            value={p.unit || 'шт'}
            disabled={!canEdit}
            onSave={async (unit) => {
              await patchProduct(p.id, { unit })
            }}
          />
        ),
      },
      {
        id: 'actions',
        label: '',
        sortable: false,
        width: 140,
        render: (p) => (
          <span style={{ display: 'inline-flex', gap: 4 }}>
            <button
              type="button"
              className="btn btn-ghost"
              data-testid="product-history"
              title="Історія цін / продажі"
              onClick={() => void openProductHistory(p)}
            >
              Історія
            </button>
            {canEdit && (
              <button
                type="button"
                className="btn btn-ghost"
                data-testid="product-duplicate"
                title="Дублювати"
                onClick={() => void duplicateProduct(p.id)}
              >
                Копія
              </button>
            )}
          </span>
        ),
      },
    ],
    [selected, canEdit, typeOptions, toast, highlightId],
  )

  async function openProductHistory(p: Product) {
    setHistoryProduct(p)
    setHistoryOpen(true)
    setHistoryLoading(true)
    setPriceHist([])
    setSalesHist(null)
    try {
      const [ph, sh] = await Promise.all([
        api<
          {
            changedAt: string
            oldRetail: number
            newRetail: number
            oldPurchase: number
            newPurchase: number
            source?: string
          }[]
        >(`/api/products/${p.id}/price-history?take=30`),
        api<{
          items: { number: string; date: string; quantity: number; price: number; amount: number }[]
          totalQty: number
          totalRevenue: number
        }>(`/api/products/${p.id}/sales-history?take=20`),
      ])
      setPriceHist(Array.isArray(ph) ? ph : [])
      setSalesHist(sh)
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Історія недоступна')
    } finally {
      setHistoryLoading(false)
    }
  }

  return (
    <div data-testid="products-page">
      <PageHeader
        title="Товари"
        subtitle={
          canEdit
            ? 'Клік по комірці — inline-редагування · Enter зберегти · Esc скасувати'
            : 'Лише перегляд'
        }
        breadcrumbs={[{ label: 'Огляд', to: '/' }, { label: 'Товари' }]}
        actions={
          canEdit ? (
            <button
              className="btn btn-primary"
              type="button"
              onClick={() => setShowForm((v) => !v)}
              data-testid="products-new"
            >
              {showForm ? 'Сховати форму' : 'Новий товар'}
            </button>
          ) : undefined
        }
      />
      {error && <ErrorPanel message={error} onRetry={() => void load()} />}

      <FilterBar
        search={{
          value: q,
          onChange: setQ,
          placeholder: 'Пошук: назва, артикул, штрихкод…',
          testId: 'products-search',
        }}
        onClear={() => setQ('')}
        extra={
          <>
            <button className="btn btn-ghost" type="button" onClick={() => void load()} disabled={loading}>
              {loading ? '…' : 'Оновити'}
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              data-testid="products-save-view"
              onClick={() => {
                if (!q.trim()) {
                  toast.warning('Введіть пошук, щоб зберегти вигляд')
                  return
                }
                setViews(saveView('products', { label: q.trim().slice(0, 40), q: q.trim() }))
                toast.success('Вигляд збережено')
                track('products.save_view')
              }}
            >
              Зберегти вигляд
            </button>
          </>
        }
      />
      {views.length > 0 && (
        <div className="filter-chips" data-testid="products-saved-views" style={{ marginBottom: '0.75rem' }}>
          {views.map((v) => (
            <button
              key={v.id}
              type="button"
              className={`chip${q === v.q ? ' active' : ''}`}
              onClick={() => {
                setQ(v.q || '')
                track('products.apply_view', { id: v.id })
              }}
            >
              {v.label}
              <span
                role="button"
                tabIndex={0}
                style={{ marginLeft: 4, opacity: 0.7 }}
                onClick={(e) => {
                  e.stopPropagation()
                  setViews(removeView('products', v.id))
                }}
                onKeyDown={(e) => {
                  if (e.key === 'Enter') {
                    e.stopPropagation()
                    setViews(removeView('products', v.id))
                  }
                }}
              >
                ×
              </span>
            </button>
          ))}
        </div>
      )}

      <div className="toolbar">
        <label className="muted" style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
          Копій
          <input
            type="number"
            min={1}
            max={20}
            value={labelCopies}
            data-testid="label-copies"
            style={{ width: 56 }}
            onChange={(e) => setLabelCopies(Math.min(20, Math.max(1, Number(e.target.value) || 1)))}
          />
        </label>
        <button
          className="btn btn-ghost"
          type="button"
          data-testid="labels-preview"
          onClick={() => void previewLabels()}
        >
          Перегляд етикеток
        </button>
        <button
          className="btn btn-ghost"
          type="button"
          data-testid="labels-print"
          onClick={() => void printLabels(false)}
        >
          Друк етикеток {selected.size ? `(${selected.size})` : ''}
        </button>
        <button
          className="btn btn-ghost"
          type="button"
          data-testid="labels-zpl"
          onClick={() => void printLabels(true)}
          title="Zebra ZPL"
        >
          ZPL
        </button>
        <button
          className="btn btn-ghost"
          type="button"
          data-testid="labels-zpl-download"
          onClick={() => void printLabels(true, true)}
          title="Завантажити .zpl"
        >
          ZPL файл
        </button>
        <button
          className="btn btn-ghost"
          type="button"
          onClick={() =>
            void downloadAuthed(`/api/products/export.csv?q=${encodeURIComponent(q)}`, 'products.csv')
          }
        >
          CSV
        </button>
        <button
          className="btn btn-ghost"
          type="button"
          data-testid="products-export-xlsx"
          onClick={() => {
            const rows: (string | number)[][] = [
              ['name', 'article', 'barcode', 'unit', 'purchase', 'retail', 'type'],
              ...items.map((p) => [
                p.name,
                p.article || '',
                p.barcode || '',
                p.unit,
                p.purchasePrice,
                p.retailPrice,
                p.productTypeName || '',
              ]),
            ]
            void import('../lib/exportExcel').then(({ downloadXlsx }) => {
              downloadXlsx(`products-${Date.now()}`, 'products', rows)
              toast.success('Excel (.xlsx) — поточна сторінка')
            })
          }}
        >
          Excel
        </button>
        {canEdit && (
          <>
            <input
              type="file"
              accept=".csv,.txt"
              data-testid="products-price-list-input"
              style={{ display: 'none' }}
              id="products-price-list"
              onChange={async (e) => {
                const file = e.target.files?.[0]
                e.target.value = ''
                if (!file) return
                try {
                  const text = await file.text()
                  const lines = text.replace(/\r\n/g, '\n').split('\n').filter(Boolean)
                  if (lines.length < 2) throw new Error('Порожній файл')
                  const rows = lines.slice(1).map((line, i) => {
                    const cols = line.split(/[;,]/).map((c) => c.trim().replace(/^"|"$/g, ''))
                    // barcode;retail  OR  barcode;article;retail
                    const three = cols.length >= 3
                    return {
                      barcode: cols[0] || null,
                      article: three ? cols[1] || null : null,
                      retailPrice: Number(three ? cols[2] : cols[1]) || 0,
                      sourceRow: i + 2,
                    }
                  }).filter((r) => (r.barcode || r.article) && r.retailPrice >= 0)
                  const dry = await api<{ updated: number; skipped: number; errors: unknown[] }>(
                    '/api/import-export/price-list?dryRun=true',
                    { method: 'POST', body: JSON.stringify(rows) },
                  )
                  const ok = await confirmDialog({
                    title: 'Прайс-лист',
                    body: `Оновити цін: ${dry.updated}, пропуск: ${dry.skipped}. Застосувати?`,
                    confirmLabel: 'Оновити ціни',
                  })
                  if (!ok) return
                  const res = await api<{ updated: number }>('/api/import-export/price-list?dryRun=false', {
                    method: 'POST',
                    body: JSON.stringify(rows),
                  })
                  toast.success(`Оновлено цін: ${res.updated}`)
                  await load()
                } catch (err) {
                  toast.error(err instanceof Error ? err.message : 'Прайс не вдався')
                }
              }}
            />
            <button
              className="btn btn-ghost"
              type="button"
              data-testid="products-price-list"
              onClick={() => document.getElementById('products-price-list')?.click()}
              title="CSV: barcode;article;retail"
            >
              Прайс CSV
            </button>
            <input
              type="file"
              accept=".xlsx,.csv,.txt"
              data-testid="products-import-xlsx-input"
              style={{ display: 'none' }}
              id="products-import-xlsx"
              onChange={async (e) => {
                const file = e.target.files?.[0]
                e.target.value = ''
                if (!file) return
                try {
                  const token = localStorage.getItem('sft_token') || ''
                  const fd = new FormData()
                  fd.append('file', file)
                  const dry = await fetch(
                    `/api/import-export/products.xlsx?dryRun=true&matchBy=barcode`,
                    {
                      method: 'POST',
                      headers: token ? { Authorization: `Bearer ${token}` } : {},
                      body: fd,
                    },
                  )
                  if (!dry.ok) {
                    const err = await dry.json().catch(() => ({}))
                    throw new Error(err.message || dry.statusText)
                  }
                  const preview = await dry.json()
                  const ok = await confirmDialog({
                    title: 'Імпорт Excel',
                    body: `Створити: ${preview.created}, оновити: ${preview.updated}, пропуск: ${preview.skipped}, помилок: ${(preview.errors || []).length}. Застосувати?`,
                    confirmLabel: 'Імпортувати',
                  })
                  if (!ok) return
                  const fd2 = new FormData()
                  fd2.append('file', file)
                  const apply = await fetch(
                    `/api/import-export/products.xlsx?dryRun=false&matchBy=barcode`,
                    {
                      method: 'POST',
                      headers: token ? { Authorization: `Bearer ${token}` } : {},
                      body: fd2,
                    },
                  )
                  if (!apply.ok) {
                    const err = await apply.json().catch(() => ({}))
                    throw new Error(err.message || apply.statusText)
                  }
                  const res = await apply.json()
                  toast.success(`Імпорт: +${res.created} / ~${res.updated}`)
                  await load()
                } catch (err) {
                  toast.error(err instanceof Error ? err.message : 'Імпорт не вдався')
                }
              }}
            />
            <button
              className="btn btn-ghost"
              type="button"
              data-testid="products-import-xlsx"
              onClick={() => document.getElementById('products-import-xlsx')?.click()}
            >
              Імпорт Excel
            </button>
          </>
        )}
        <button
          className="btn btn-ghost"
          type="button"
          data-testid="products-export-xlsx-all"
          onClick={async () => {
            try {
              toast.info('Експорт каталогу…')
              const res = await api<{
                items: Product[]
                total: number
                truncated?: boolean
              }>(`/api/products/export-all?q=${encodeURIComponent(q)}&max=50000`)
              const rows: (string | number)[][] = [
                ['name', 'article', 'barcode', 'unit', 'purchase', 'retail', 'type'],
                ...res.items.map((p) => [
                  p.name,
                  p.article || '',
                  p.barcode || '',
                  p.unit,
                  p.purchasePrice,
                  p.retailPrice,
                  p.productTypeName || '',
                ]),
              ]
              const { downloadXlsx } = await import('../lib/exportExcel')
              downloadXlsx(`products-all-${Date.now()}`, 'catalog', rows)
              toast.success(
                `Excel: ${res.items.length} товарів`,
                res.truncated ? `обрізано з ${res.total}` : undefined,
              )
            } catch (e) {
              toast.error(e instanceof Error ? e.message : 'Експорт не вдався')
            }
          }}
        >
          Excel (усі)
        </button>
        {canEdit && (
          <>
            <button className="btn btn-ghost" type="button" onClick={() => bulkMarkup(5)} title="Роздріб +5%">
              +5% ціна
            </button>
            <button className="btn btn-ghost" type="button" onClick={() => bulkMarkup(10)} title="Роздріб +10%">
              +10% ціна
            </button>
            <button
              className="btn btn-ghost"
              type="button"
              disabled={!selected.size}
              onClick={async () => {
                const ok = await confirmDialog({
                  title: `Архівувати ${selected.size} товар(ів)?`,
                  body: 'Товари зникнуть з активного каталогу (soft-delete).',
                  confirmLabel: 'В архів',
                  danger: true,
                })
                if (!ok) return
                setError('')
                const ids = [...selected]
                try {
                  for (const id of ids) {
                    await api(`/api/products/${id}/archive`, { method: 'POST' })
                  }
                  setSelected(new Set())
                  await load()
                  toast.undo(
                    `Архівовано: ${ids.length}`,
                    async () => {
                      try {
                        for (const id of ids) {
                          await api(`/api/products/${id}/restore`, { method: 'POST' })
                        }
                        toast.success('Відновлено з архіву')
                        await load()
                        track('products.restore', { n: ids.length })
                      } catch (e) {
                        toast.error(e instanceof Error ? e.message : 'Не вдалося відновити')
                      }
                    },
                    'Натисніть «Скасувати» протягом 5 с',
                  )
                  track('products.archive', { n: ids.length })
                } catch (e) {
                  setError(e instanceof Error ? e.message : 'Помилка архіву')
                }
              }}
            >
              В архів
            </button>
          </>
        )}
      </div>

      <div className="card" style={{ marginBottom: '1rem' }}>
        <strong>Види товарів</strong>
        <div className="toolbar" style={{ marginTop: '0.5rem' }}>
          {types.map((t) => (
            <span key={t.id} className="badge badge-ok">
              {t.name}
            </span>
          ))}
          {canEdit && (
            <>
              <input
                placeholder="Новий вид"
                value={newType}
                onChange={(e) => setNewType(e.target.value)}
                style={{ minWidth: 140 }}
              />
              <button className="btn btn-ghost" type="button" onClick={addType}>
                +
              </button>
            </>
          )}
        </div>
      </div>

      {showForm && canEdit && (
        <form className="card" style={{ marginBottom: '1rem' }} onSubmit={onCreate} data-testid="product-create-form">
          <div className="grid-2">
            <label className="field">
              <span className="muted">Назва *</span>
              <input
                required
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                data-testid="product-name"
              />
            </label>
            <label className="field">
              <span className="muted">Вид</span>
              <select value={form.productTypeId} onChange={(e) => setForm({ ...form, productTypeId: e.target.value })}>
                <option value="">—</option>
                {types.map((t) => (
                  <option key={t.id} value={t.id}>
                    {t.name}
                  </option>
                ))}
              </select>
            </label>
            <label className="field">
              <span className="muted">Артикул</span>
              <input value={form.article} onChange={(e) => setForm({ ...form, article: e.target.value })} />
            </label>
            <label className="field">
              <span className="muted">Штрихкод (EAN-13)</span>
              <div className="toolbar" style={{ gap: 6 }}>
                <input
                  style={{ flex: 1 }}
                  value={form.barcode}
                  onChange={(e) => {
                    setForm({ ...form, barcode: e.target.value })
                    setBarcodeHint('')
                  }}
                  onBlur={() => void checkBarcode()}
                  placeholder="порожньо = авто при збереженні"
                  data-testid="product-barcode"
                />
                <button className="btn btn-ghost" type="button" onClick={genBarcode}>
                  EAN-13
                </button>
                <button
                  className="btn btn-ghost"
                  type="button"
                  data-testid="product-barcode-check"
                  onClick={() => void checkBarcode()}
                >
                  Перевірити
                </button>
              </div>
              {barcodeHint && (
                <span className="muted" style={{ fontSize: '0.85rem' }} data-testid="product-barcode-hint">
                  {barcodeHint}
                </span>
              )}
            </label>
            <label className="field">
              <span className="muted">Од. виміру</span>
              <input value={form.unit} onChange={(e) => setForm({ ...form, unit: e.target.value })} />
            </label>
            <label className="field">
              <span className="muted">Закупівельна</span>
              <input
                type="number"
                step="0.01"
                value={form.purchasePrice}
                onChange={(e) => setForm({ ...form, purchasePrice: Number(e.target.value) })}
                data-testid="product-purchase"
              />
            </label>
            <label className="field">
              <span className="muted">Роздрібна</span>
              <input
                type="number"
                step="0.01"
                value={form.retailPrice}
                onChange={(e) => setForm({ ...form, retailPrice: Number(e.target.value) })}
                data-testid="product-retail"
              />
            </label>
          </div>
          <div style={{ marginTop: '1rem' }}>
            <button className="btn btn-success" type="submit" data-testid="product-save">
              Зберегти
            </button>
          </div>
        </form>
      )}

      <DataTable
        rows={items}
        rowKey={(p) => p.id}
        storageKey="products"
        emptyText="Нічого не знайдено — додайте товар або змініть пошук"
        emptyHint={q ? `Запит: «${q}»` : 'Створіть перший товар кнопкою вище'}
        maxHeight="min(60vh, 560px)"
        loading={loading}
        pageSize={pageSize}
        serverTotal={total}
        serverPage={page}
        onServerPageChange={setPage}
        selectedKeys={selected}
        onSelectedKeysChange={setSelected}
        bulkActions={
          canEdit ? (
            <>
              <button type="button" className="btn btn-ghost" onClick={() => bulkMarkup(5)}>
                +5%
              </button>
              <button type="button" className="btn btn-ghost" onClick={() => bulkMarkup(10)}>
                +10%
              </button>
              <button type="button" className="btn btn-ghost" onClick={() => printLabels(false)}>
                Етикетки
              </button>
            </>
          ) : (
            <button type="button" className="btn btn-ghost" onClick={() => printLabels(false)}>
              Етикетки
            </button>
          )
        }
        onExportCsv={() =>
          void downloadAuthed(`/api/products/export.csv?q=${encodeURIComponent(q)}`, 'products.csv')
        }
        columns={productColumns}
      />

      {historyOpen && historyProduct && (
        <div
          className="pos-modal"
          data-testid="product-history-drawer"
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
          onClick={() => setHistoryOpen(false)}
        >
          <div
            className="card"
            style={{
              width: 'min(420px, 100%)',
              height: '100%',
              margin: 0,
              borderRadius: 0,
              overflow: 'auto',
              padding: 16,
            }}
            onClick={(e) => e.stopPropagation()}
          >
            <div className="toolbar" style={{ justifyContent: 'space-between' }}>
              <div>
                <h2 style={{ margin: 0, fontSize: '1.1rem' }}>{historyProduct.name}</h2>
                <p className="muted" style={{ margin: '4px 0 0' }}>
                  Ціни · продажі
                </p>
              </div>
              <button type="button" className="btn btn-ghost" onClick={() => setHistoryOpen(false)}>
                Закрити
              </button>
            </div>
            {historyLoading ? (
              <p className="muted">Завантаження…</p>
            ) : (
              <>
                <h3 style={{ fontSize: '0.95rem', marginTop: 16 }}>Історія цін</h3>
                {priceHist.length === 0 ? (
                  <p className="muted">Немає змін цін</p>
                ) : (
                  <ul style={{ paddingLeft: '1.1rem', fontSize: '0.85rem' }}>
                    {priceHist.map((h, i) => (
                      <li key={i} style={{ marginBottom: 6 }}>
                        {new Date(h.changedAt).toLocaleString('uk-UA')}
                        {': роздріб '}
                        <span className="money">
                          {h.oldRetail?.toFixed?.(2) ?? h.oldRetail} → {h.newRetail?.toFixed?.(2) ?? h.newRetail}
                        </span>
                        {h.source ? ` · ${h.source}` : ''}
                      </li>
                    ))}
                  </ul>
                )}
                <h3 style={{ fontSize: '0.95rem', marginTop: 16 }}>Останні продажі</h3>
                {salesHist && salesHist.items.length > 0 ? (
                  <>
                    <p className="muted" style={{ fontSize: '0.85rem' }}>
                      Разом: {salesHist.totalQty} · {salesHist.totalRevenue.toFixed(2)} ₴
                    </p>
                    <table style={{ width: '100%', fontSize: '0.85rem' }}>
                      <thead>
                        <tr>
                          <th align="left">Чек</th>
                          <th align="right">К-сть</th>
                          <th align="right">Сума</th>
                        </tr>
                      </thead>
                      <tbody>
                        {salesHist.items.map((r, i) => (
                          <tr key={i}>
                            <td>
                              {r.number}
                              <div className="muted" style={{ fontSize: '0.75rem' }}>
                                {new Date(r.date).toLocaleString('uk-UA')}
                              </div>
                            </td>
                            <td align="right" className="money">
                              {r.quantity}
                            </td>
                            <td align="right" className="money">
                              {r.amount.toFixed(2)}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </>
                ) : (
                  <p className="muted">Продажів ще немає</p>
                )}
              </>
            )}
          </div>
        </div>
      )}

      <PrintPreviewModal
        open={labelPreview}
        onClose={() => setLabelPreview(false)}
        title="Перегляд етикеток"
        contentType="text"
        content={
          labelPreviewText ||
          (selected.size ? items.filter((p) => selected.has(p.id)) : items.slice(0, 10))
            .map(
              (p) =>
                `${p.name}\n${p.barcode || p.article || '—'}\n${p.retailPrice.toFixed(2)} ₴\n--------------------`,
            )
            .join('\n')
        }
        printLabel="Друкувати"
        onPrint={async () => {
          await printLabels(false)
          setLabelPreview(false)
        }}
      />
    </div>
  )
}
