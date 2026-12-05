import { useEffect } from 'react'
import { IconPrinter, IconX } from './Icons'
import './PrintPreviewModal.css'

export type PrintPreviewProps = {
  open: boolean
  onClose: () => void
  title?: string
  /** HTML or plain text body for preview */
  content: string
  contentType?: 'html' | 'text' | 'zpl'
  onPrint?: () => void | Promise<void>
  printLabel?: string
}

export function PrintPreviewModal({
  open,
  onClose,
  title = 'Попередній перегляд друку',
  content,
  contentType = 'text',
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
          {contentType === 'html' ? (
            <div className="print-preview-html" dangerouslySetInnerHTML={{ __html: content }} />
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

/** Build a simple receipt HTML preview from cart-like lines. */
export function buildReceiptPreviewHtml(opts: {
  number?: string
  lines: { name: string; qty: number; sum: number }[]
  total: number
  shopName?: string
}) {
  const rows = opts.lines
    .map(
      (l) =>
        `<tr><td>${escapeHtml(l.name)}</td><td class="r">${l.qty}</td><td class="r">${l.sum.toFixed(2)}</td></tr>`,
    )
    .join('')
  return `<div class="rcpt">
    <h3>${escapeHtml(opts.shopName || 'Торг Софт')}</h3>
    <p class="muted">Чек ${escapeHtml(opts.number || 'чернетка')}</p>
    <table><thead><tr><th>Товар</th><th class="r">К-сть</th><th class="r">Сума</th></tr></thead>
    <tbody>${rows}</tbody></table>
    <p class="total"><strong>Разом: ${opts.total.toFixed(2)} ₴</strong></p>
  </div>`
}

function escapeHtml(s: string) {
  return s
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
}
