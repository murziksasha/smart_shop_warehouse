import { useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import {
  buildAttentionFromDash,
  dismissAttention,
  loadDismissed,
  type AttentionItem,
} from '../lib/attention'
import { IconAlert } from './Icons'
import { track } from '../lib/telemetry'
import './AttentionList.css'

type Props = {
  dash: { openShifts?: number; lowStockCount?: number; unreadNotifications?: number } | null
  extra?: AttentionItem[]
  compact?: boolean
}

export function AttentionList({ dash, extra = [], compact }: Props) {
  const [dismissed, setDismissed] = useState(loadDismissed)

  const items = useMemo(() => {
    const all = [...buildAttentionFromDash(dash), ...extra]
    return all.filter((a) => !dismissed.has(a.id))
  }, [dash, extra, dismissed])

  if (items.length === 0) {
    if (compact) return null
    return (
      <div className="card attention-empty muted" data-testid="attention-list">
        Немає пунктів, що потребують уваги
      </div>
    )
  }

  return (
    <div className={`card attention-panel${compact ? ' compact' : ''}`} data-testid="attention-list">
      <strong style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
        <IconAlert size={16} /> Потребує уваги
        <span className="badge badge-draft">{items.length}</span>
      </strong>
      <div className="attention-list" style={{ marginTop: 10 }}>
        {items.map((a) => (
          <div key={a.id} className={`attention-item ${a.tone}`} data-attention-id={a.id}>
            <div>
              <div style={{ fontWeight: 600 }}>{a.title}</div>
              <div className="muted" style={{ fontSize: '0.85rem' }}>
                {a.body}
              </div>
            </div>
            <div className="toolbar" style={{ margin: 0 }}>
              <Link
                className="btn btn-ghost"
                to={a.to}
                onClick={() => track('attention.open', { id: a.id })}
              >
                Відкрити
              </Link>
              <button
                type="button"
                className="btn btn-ghost"
                onClick={() => {
                  dismissAttention(a.id)
                  setDismissed(loadDismissed())
                  track('attention.dismiss', { id: a.id })
                }}
              >
                Приховати
              </button>
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}
