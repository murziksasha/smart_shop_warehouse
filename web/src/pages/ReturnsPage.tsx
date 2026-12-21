import { useEffect, useState } from 'react'
import { api, type Doc, DocumentType, money } from '../api/client'
import { DocumentWizard } from '../components/DocumentWizard'
import { useAuth } from '../store/auth'

export function ReturnsPage() {
  const { hasPermission } = useAuth()
  const canSupplierReturn = hasPermission('documents.post')
  const [sales, setSales] = useState<Doc[]>([])
  const [msg, setMsg] = useState('')
  const [err, setErr] = useState('')
  const [tab, setTab] = useState<'from-sale' | 'customer' | 'supplier'>('from-sale')

  async function loadSales() {
    setSales(await api<Doc[]>(`/api/documents?type=${DocumentType.Sale}&take=50`))
  }

  useEffect(() => {
    loadSales().catch((e) => setErr(e.message))
  }, [])

  async function returnSale(saleId: string) {
    setErr('')
    setMsg('')
    try {
      const doc = await api<Doc>(`/api/documents/sales/${saleId}/return`, {
        method: 'POST',
        body: JSON.stringify({}),
      })
      setMsg(`Повернення ${doc.number}: ${money(doc.totalAmount)}`)
      await loadSales()
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'Помилка')
    }
  }

  return (
    <div>
      <div className="toolbar">
        <button className={`btn ${tab === 'from-sale' ? 'btn-primary' : 'btn-ghost'}`} type="button" onClick={() => setTab('from-sale')}>
          По чеку
        </button>
        <button className={`btn ${tab === 'customer' ? 'btn-primary' : 'btn-ghost'}`} type="button" onClick={() => setTab('customer')}>
          Від клієнта
        </button>
        {canSupplierReturn && (
          <button className={`btn ${tab === 'supplier' ? 'btn-primary' : 'btn-ghost'}`} type="button" onClick={() => setTab('supplier')}>
            Постачальнику
          </button>
        )}
      </div>

      {err && <div className="error-box">{err}</div>}
      {msg && <div className="card" style={{ marginBottom: '1rem', borderColor: 'rgba(34,197,94,0.4)' }}>{msg}</div>}

      {tab === 'from-sale' && (
        <div>
          <h1 className="page-title">Повернення по реалізації</h1>
          <p className="page-sub">Повне повернення проведеного чека зі складу</p>
          <div className="card" style={{ padding: 0 }}>
            <table>
              <thead>
                <tr>
                  <th>Номер</th>
                  <th>Дата</th>
                  <th>Сума</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {sales.filter((s) => s.status === 1).map((s) => (
                  <tr key={s.id}>
                    <td>{s.number}</td>
                    <td>{new Date(s.documentDate).toLocaleString('uk-UA')}</td>
                    <td>{money(s.totalAmount)}</td>
                    <td>
                      <button className="btn btn-danger" type="button" onClick={() => returnSale(s.id)}>
                        Повернути
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            {sales.filter((s) => s.status === 1).length === 0 && (
              <div className="empty">Немає проведених продажів</div>
            )}
          </div>
        </div>
      )}

      {tab === 'customer' && (
        <DocumentWizard
          title="Повернення від клієнта"
          subtitle="Повернення товару на склад"
          documentType={DocumentType.CustomerReturn}
          partnerKind={1}
          showPrices="retail"
          submitLabel="Провести повернення"
        />
      )}

      {tab === 'supplier' && canSupplierReturn && (
        <DocumentWizard
          title="Повернення постачальнику"
          subtitle="Списання зі складу на постачальника"
          documentType={DocumentType.SupplierReturn}
          partnerKind={2}
          showPrices="purchase"
          priceLabel="Закуп"
          submitLabel="Провести повернення"
        />
      )}
    </div>
  )
}
