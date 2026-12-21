import { useEffect } from 'react'
import { IconPrinter, IconX } from './Icons'
import './PrintPreviewModal.css'

export type ReceiptPreviewData = {
  number?: string
  lines: { name: string; qty: number; sum: number }[]
  total: number
  shopName?: string
}

export type PrintPreviewProps = {
  open: boolean
  onClose: () => void
  title?: string
  /** Plain text / ZPL body for preview */
  content?: string
  contentType?: 'html' | 'text' | 'zpl'
  receipt?: ReceiptPreviewData
  onPrint?: () => void | Promise<void>
  printLabel?: string
}

export function PrintPreviewModal({
  open,
  onClose,
  title = 'Попередній перегляд друку',
  content = '',
  receipt,
  onPrint,
  printLabel = 'Друкувати',
}: PrintPreviewProps) {
  useEffect(() => {
    if (!open) return
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose()
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open, onClose])

  if (!open) return null

  return (
    <div className="print-preview-backdrop modal-backdrop" role="dialog" aria-modal="true" data-testid="print-preview">
      <div className="print-preview-card card modal-card">
        <div className="print-preview-head">
          <strong>{title}</strong>
          <button type="button" className="btn btn-ghost" onClick={onClose} aria-label="Закрити">
            <IconX size={18} />
          </button>
        </div>
        <div className="print-preview-body">
          {receipt ? (
            <div className="print-preview-html">
              <div className="rcpt">
                <h3>{receipt.shopName || 'Торг Софт'}</h3>
                <p className="muted">Чек {receipt.number || 'чернетка'}</p>
                <table>
                  <thead>
                    <tr>
                      <th>Товар</th>
                      <th className="r">К-сть</th>
                      <th className="r">Сума</th>
                    </tr>
                  </thead>
                  <tbody>
                    {receipt.lines.map((l, i) => (
                      <tr key={i}>
                        <td>{l.name}</td>
                        <td className="r">{l.qty}</td>
                        <td className="r">{l.sum.toFixed(2)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
                <p className="total">
                  <strong>Разом: {receipt.total.toFixed(2)} ₴</strong>
                </p>
              </div>
            </div>
          ) : (
            <pre className="print-preview-pre">{content}</pre>
          )}
        </div>
        <div className="print-preview-actions">
          <button type="button" className="btn btn-ghost" onClick={onClose}>
            Скасувати
          </button>
          {onPrint && (
            <button
              type="button"
              className="btn btn-primary"
              data-testid="print-preview-confirm"
              onClick={() => void onPrint()}
            >
              <IconPrinter size={16} /> {printLabel}
            </button>
          )}
        </div>
      </div>
    </div>
  )
}
