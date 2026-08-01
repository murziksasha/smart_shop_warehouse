import { useEffect, useMemo, useState, type FormEvent } from 'react'
import { api, downloadAuthed, type Product } from '../api/client'
import { DataTable, type DataColumn } from '../components/DataTable'

type ProductType = { id: string; name: string }

export function ProductsPage() {
  const [items, setItems] = useState<Product[]>([])
  const [types, setTypes] = useState<ProductType[]>([])
  const [q, setQ] = useState('')
  const [error, setError] = useState('')
  const [msg, setMsg] = useState('')
  const [showForm, setShowForm] = useState(false)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [newType, setNewType] = useState('')
  const [form, setForm] = useState({
    name: '',
    article: '',
    barcode: '',
    unit: 'шт',
    purchasePrice: 0,
    retailPrice: 0,
    productTypeId: '',
  })

  async function load(search = q) {
    const [p, t] = await Promise.all([
      api<Product[]>(`/api/products?q=${encodeURIComponent(search)}`),
      api<ProductType[]>('/api/products/types'),
    ])
    setItems(p)
    setTypes(t)
  }

  useEffect(() => {
    load().catch((e) => setError(e.message))
  }, [])

  async function onCreate(e: FormEvent) {
    e.preventDefault()
    setError('')
    try {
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
      await load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Помилка')
    }
  }

  async function addType() {
    if (!newType.trim()) return
    await api('/api/products/types', { method: 'POST', body: JSON.stringify({ name: newType.trim() }) })
    setNewType('')
    setTypes(await api('/api/products/types'))
  }

  function toggle(id: string) {
    setSelected((prev) => {
      const n = new Set(prev)
      if (n.has(id)) n.delete(id)
      else n.add(id)
      return n
    })
  }

  async function printLabels(zpl = false) {
    setMsg('')
    setError('')
    try {
      const ids = selected.size ? [...selected] : items.slice(0, 20).map((p) => p.id)
      const path = zpl ? '/api/print/labels/zpl' : '/api/print/labels'
      const res = await api<{ sentToAgent: boolean; agentStatus?: string; count?: number }>(path, {
        method: 'POST',
        body: JSON.stringify({ productIds: ids, copies: 1 }),
      })
      setMsg(
        res.sentToAgent
          ? `${zpl ? 'ZPL ' : ''}етикетки відправлено (${res.count ?? ids.length})`
          : `Етикетки у спул (agent: ${res.agentStatus || 'offline'})`,
      )
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка друку')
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

  async function bulkMarkup(percent: number) {
    if (!selected.size) {
      setError('Оберіть товари для масової переоцінки')
      return
    }
    setError('')
    setMsg('')
    try {
      const res = await api<{ updated: number }>('/api/products/bulk-reprice', {
        method: 'POST',
        body: JSON.stringify({
          percentMarkup: percent,
          items: [...selected].map((id) => ({ productId: id })),
        }),
      })
      setMsg(`Оновлено цін: ${res.updated} (+${percent}%)`)
      await load()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Помилка переоцінки')
    }
  }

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
        render: (p) => p.name,
      },
      {
        id: 'article',
        label: 'Артикул',
        sortValue: (p) => p.article || '',
        render: (p) => <span className="muted">{p.article || '—'}</span>,
      },
      {
        id: 'barcode',
        label: 'Штрихкод',
        sortValue: (p) => p.barcode || '',
        render: (p) => <code>{p.barcode || '—'}</code>,
      },
      {
        id: 'purchase',
        label: 'Закуп',
        align: 'right',
        sortValue: (p) => p.purchasePrice,
        render: (p) => p.purchasePrice.toFixed(2),
      },
      {
        id: 'retail',
        label: 'Роздріб',
        align: 'right',
        sortValue: (p) => p.retailPrice,
        render: (p) => <strong>{p.retailPrice.toFixed(2)}</strong>,
      },
      {
        id: 'type',
        label: 'Вид',
        defaultVisible: true,
        sortValue: (p) => p.productTypeName || '',
        render: (p) => <span className="muted">{p.productTypeName || '—'}</span>,
      },
      {
        id: 'unit',
        label: 'Од.',
        defaultVisible: false,
        sortValue: (p) => p.unit || '',
        render: (p) => p.unit || '—',
      },
    ],
    [selected],
  )

  return (
    <div>
      <h1 className="page-title">Товари</h1>
      <p className="page-sub">Каталог, види, штрихкоди, етикетки, масова переоцінка</p>
      {error && <div className="error-box">{error}</div>}
      {msg && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{msg}</div>}

      <div className="toolbar">
        <input
          placeholder="Пошук: назва, артикул, штрихкод…"
          value={q}
          onChange={(e) => setQ(e.target.value)}
          onKeyDown={(e) => e.key === 'Enter' && load()}
        />
        <button className="btn btn-ghost" type="button" onClick={() => load()}>
          Знайти
        </button>
        <button className="btn btn-primary" type="button" onClick={() => setShowForm((v) => !v)}>
          {showForm ? 'Сховати форму' : 'Новий товар'}
        </button>
        <button className="btn btn-ghost" type="button" onClick={() => printLabels(false)}>
          Друк етикеток {selected.size ? `(${selected.size})` : ''}
        </button>
        <button className="btn btn-ghost" type="button" onClick={() => printLabels(true)} title="Zebra ZPL">
          ZPL
        </button>
        <button
          className="btn btn-ghost"
          type="button"
          onClick={() => void downloadAuthed(`/api/products/export.csv?q=${encodeURIComponent(q)}`, 'products.csv')}
        >
          CSV
        </button>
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
            if (!confirm(`Архівувати ${selected.size} товар(ів)?`)) return
            setError('')
            try {
              for (const id of selected) {
                await api(`/api/products/${id}/archive`, { method: 'POST' })
              }
              setMsg(`Архівовано: ${selected.size}`)
              setSelected(new Set())
              await load()
            } catch (e) {
              setError(e instanceof Error ? e.message : 'Помилка архіву')
            }
          }}
        >
          В архів
        </button>
      </div>

      <div className="card" style={{ marginBottom: '1rem' }}>
        <strong>Види товарів</strong>
        <div className="toolbar" style={{ marginTop: '0.5rem' }}>
          {types.map((t) => (
            <span key={t.id} className="badge badge-ok">
              {t.name}
            </span>
          ))}
          <input placeholder="Новий вид" value={newType} onChange={(e) => setNewType(e.target.value)} style={{ minWidth: 140 }} />
          <button className="btn btn-ghost" type="button" onClick={addType}>
            +
          </button>
        </div>
      </div>

      {showForm && (
        <form className="card" style={{ marginBottom: '1rem' }} onSubmit={onCreate}>
          <div className="grid-2">
            <label className="field">
              <span className="muted">Назва *</span>
              <input required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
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
                  onChange={(e) => setForm({ ...form, barcode: e.target.value })}
                  placeholder="порожньо = авто при збереженні"
                />
                <button className="btn btn-ghost" type="button" onClick={genBarcode}>
                  EAN-13
                </button>
              </div>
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
              />
            </label>
            <label className="field">
              <span className="muted">Роздрібна</span>
              <input
                type="number"
                step="0.01"
                value={form.retailPrice}
                onChange={(e) => setForm({ ...form, retailPrice: Number(e.target.value) })}
              />
            </label>
          </div>
          <div style={{ marginTop: '1rem' }}>
            <button className="btn btn-success" type="submit">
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
        maxHeight="min(60vh, 560px)"
        onExportCsv={() =>
          void downloadAuthed(`/api/products/export.csv?q=${encodeURIComponent(q)}`, 'products.csv')
        }
        columns={productColumns}
      />
    </div>
  )
}
