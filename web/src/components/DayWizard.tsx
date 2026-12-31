import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { api, money } from '../api/client'
import { track } from '../lib/telemetry'
import './DayWizard.css'

type StepId = 'shift' | 'receipt' | 'pos' | 'close' | 'backup'

type Step = {
  id: StepId
  title: string
  body: string
  to: string
  cta: string
  optional?: boolean
}

const STEPS: Step[] = [
  {
    id: 'shift',
    title: 'Відкрити зміну',
    body: 'На касі натисніть «Відкрити зміну». Без зміни продаж не проведеться.',
    to: '/pos',
    cta: 'Каса →',
  },
  {
    id: 'receipt',
    title: 'Прихід (за потреби)',
    body: 'Якщо привезли товар — створіть і проведіть прихід, щоб були залишки.',
    to: '/receipts',
    cta: 'Прихід →',
    optional: true,
  },
  {
    id: 'pos',
    title: 'Продажі',
    body: 'Скануйте штрихкоди, F8 — готівка, F9 — відкласти чек. Esc — скасувати останній рядок.',
    to: '/pos',
    cta: 'На касу →',
  },
  {
    id: 'close',
    title: 'Z / закрити зміну',
    body: 'Перегляньте підсумок дня нижче, потім на касі «Z / Закрити».',
    to: '/pos?close=1',
    cta: 'Закрити зміну →',
  },
  {
    id: 'backup',
    title: 'Бекап',
    body: 'Зробіть резервну копію БД (особливо перед оновленням). Кнопка «Зараз» — швидкий day-бекап.',
    to: '/settings',
    cta: 'Налаштування →',
  },
]

const STORAGE = 'sft_day_wizard'

type DayChecklist = {
  openShiftsCount: number
  salesCount: number
  salesSum: number
  cash: number
  card: number
  returnsCount: number
  draftDocuments: number
  failedFiscal: number
  closedShiftsToday: number
  suggested?: {
    openShiftDone?: boolean
    salesDone?: boolean
    closeDone?: boolean
    needsClose?: boolean
    needsFiscalCheck?: boolean
  }
}

function todayKey() {
  return new Date().toISOString().slice(0, 10)
}

export function DayWizard() {
  const [open, setOpen] = useState(() => localStorage.getItem(STORAGE + '_hide') !== '1')
  const [done, setDone] = useState<Record<string, boolean>>(() => {
    try {
      const raw = JSON.parse(localStorage.getItem(STORAGE) || '{}') as {
        day?: string
        steps?: Record<string, boolean>
      }
      if (!raw.day && !raw.steps) return raw as Record<string, boolean>
      if (raw.day === todayKey()) return raw.steps || {}
      return {}
    } catch {
      return {}
    }
  })
  const [checklist, setChecklist] = useState<DayChecklist | null>(null)
  const [apiHint, setApiHint] = useState('')
  const [backupBusy, setBackupBusy] = useState(false)
  const [backupMsg, setBackupMsg] = useState('')

  // Wave 26 + 41: API-driven day state + checklist
  useEffect(() => {
    let cancelled = false
    Promise.all([
      api<DayChecklist>('/api/ops/day-checklist').catch(() => null),
      api<{ openShifts?: number; salesCount?: number; closedShifts?: number }>('/api/reports/day-close').catch(
        () => null,
      ),
      api<{ salesTodayCount?: number; openShifts?: number }>('/api/dashboard').catch(() => null),
    ]).then(([cl, dayClose, dash]) => {
      if (cancelled) return
      if (cl) setChecklist(cl)

      const opens = Number(cl?.openShiftsCount ?? dayClose?.openShifts ?? dash?.openShifts ?? 0)
      const sales = Number(cl?.salesCount ?? dayClose?.salesCount ?? dash?.salesTodayCount ?? 0)
      const closed = Number(cl?.closedShiftsToday ?? dayClose?.closedShifts ?? 0)

      setDone((prev) => {
        const next = { ...prev }
        if (cl?.suggested?.openShiftDone || opens > 0 || sales > 0) next.shift = true
        if (cl?.suggested?.salesDone || sales > 0) next.pos = true
        if (cl?.suggested?.closeDone || (closed > 0 && opens === 0)) next.close = true
        localStorage.setItem(STORAGE, JSON.stringify({ day: todayKey(), steps: next }))
        return next
      })

      const parts: string[] = []
      if (opens > 0) parts.push(`${opens} відкр. змін`)
      if (sales > 0) parts.push(`${sales} чеків`)
      if (closed > 0) parts.push(`${closed} закр.`)
      if ((cl?.draftDocuments ?? 0) > 0) parts.push(`${cl!.draftDocuments} чернеток`)
      if ((cl?.failedFiscal ?? 0) > 0) parts.push(`${cl!.failedFiscal} фіск. помилок`)
      setApiHint(parts.join(' · '))
    })
    return () => {
      cancelled = true
    }
  }, [])

  const progress = useMemo(() => {
    const required = STEPS.filter((s) => !s.optional)
    const doneReq = required.filter((s) => done[s.id]).length
    return { doneReq, totalReq: required.length, pct: Math.round((doneReq / required.length) * 100) }
  }, [done])

  function persist(next: Record<string, boolean>) {
    localStorage.setItem(STORAGE, JSON.stringify({ day: todayKey(), steps: next }))
  }

  function toggle(id: StepId) {
    setDone((prev) => {
      const next = { ...prev, [id]: !prev[id] }
      persist(next)
      track('day_wizard.toggle', { id, done: !!next[id] })
      return next
    })
  }

  function reset() {
    setDone({})
    localStorage.removeItem(STORAGE)
    track('day_wizard.reset')
  }

  /** Wave 44: quick day backup without leaving dashboard. */
  async function runDayBackup() {
    setBackupBusy(true)
    setBackupMsg('')
    try {
      const res = await api<{ fileName?: string; sizeBytes?: number }>('/api/backup/day', { method: 'POST' })
      setBackupMsg(res.fileName ? `OK: ${res.fileName}` : 'Бекап створено')
      setDone((prev) => {
        const next = { ...prev, backup: true }
        persist(next)
        return next
      })
      track('day_wizard.backup_day')
    } catch (e) {
      setBackupMsg(e instanceof Error ? e.message : 'Помилка бекапу')
    } finally {
      setBackupBusy(false)
    }
  }

  if (!open) {
    return (
      <button
        className="btn btn-ghost day-wizard-reopen"
        type="button"
        onClick={() => {
          localStorage.removeItem(STORAGE + '_hide')
          setOpen(true)
        }}
      >
        Показати «День магазину»
      </button>
    )
  }

  return (
    <div className="day-wizard card" data-testid="day-wizard">
      <div className="day-wizard-head">
        <div>
          <strong>День магазину</strong>
          <div className="muted" style={{ fontSize: '0.85rem' }}>
            5 кроків · прогрес {progress.doneReq}/{progress.totalReq}
            {apiHint ? ` · ${apiHint}` : ''}
          </div>
        </div>
        <div className="toolbar" style={{ margin: 0 }}>
          <button className="btn btn-ghost" type="button" onClick={reset}>
            Скинути
          </button>
          <button
            className="btn btn-ghost"
            type="button"
            onClick={() => {
              localStorage.setItem(STORAGE + '_hide', '1')
              setOpen(false)
            }}
          >
            Сховати
          </button>
        </div>
      </div>

      <div className="day-wizard-bar">
        <div className="day-wizard-bar-fill" style={{ width: `${progress.pct}%` }} />
      </div>

      {/* Wave 41: live day totals for close polish */}
      {checklist && (
        <div className="day-wizard-summary" data-testid="day-wizard-summary" style={{ margin: '10px 0' }}>
          <div className="grid-2" style={{ gap: 8 }}>
            <div className="card" style={{ padding: '8px 10px', margin: 0 }}>
              <div className="muted" style={{ fontSize: '0.75rem' }}>
                Продажі сьогодні
              </div>
              <div style={{ fontWeight: 700 }} className="money">
                {money(checklist.salesSum)} · {checklist.salesCount} чек.
              </div>
            </div>
            <div className="card" style={{ padding: '8px 10px', margin: 0 }}>
              <div className="muted" style={{ fontSize: '0.75rem' }}>
                Готівка / картка
              </div>
              <div style={{ fontWeight: 700 }} className="money">
                {money(checklist.cash)} / {money(checklist.card)}
              </div>
            </div>
          </div>
          {checklist.suggested?.needsClose && (
            <div className="pos-offline-banner" style={{ marginTop: 8 }} role="status">
              <strong>Зміна відкрита</strong>
              <span>
                <Link to="/pos?close=1" onClick={() => track('day_wizard.close_cta')}>
                  Закрити Z →
                </Link>
              </span>
            </div>
          )}
          {checklist.suggested?.needsFiscalCheck && (
            <div className="error-box" style={{ marginTop: 8 }} role="alert">
              Є помилки фіскалізації ({checklist.failedFiscal}) — перевірте пРРО
            </div>
          )}
          {(checklist.draftDocuments ?? 0) > 0 && (
            <div className="muted" style={{ marginTop: 6, fontSize: '0.85rem' }}>
              <Link to="/documents?status=0">Чернетки: {checklist.draftDocuments}</Link>
              {checklist.returnsCount > 0 ? ` · повернень: ${checklist.returnsCount}` : ''}
            </div>
          )}
        </div>
      )}

      <ol className="day-wizard-steps">
        {STEPS.map((s, i) => {
          const isDone = !!done[s.id]
          return (
            <li key={s.id} className={isDone ? 'done' : ''} data-step={s.id}>
              <label className="day-wizard-check">
                <input type="checkbox" checked={isDone} onChange={() => toggle(s.id)} />
                <span className="day-wizard-num">{i + 1}</span>
                <div>
                  <div className="day-wizard-title">
                    {s.title}
                    {s.optional && <span className="muted"> · опційно</span>}
                    {isDone && (
                      <span className="badge badge-ok" style={{ marginLeft: 6 }}>
                        OK
                      </span>
                    )}
                  </div>
                  <div className="muted" style={{ fontSize: '0.85rem' }}>
                    {s.body}
                  </div>
                  {s.id === 'backup' ? (
                    <div className="toolbar" style={{ marginTop: 6, gap: 8, flexWrap: 'wrap' }}>
                      <button
                        type="button"
                        className="btn btn-primary"
                        data-testid="day-wizard-backup"
                        disabled={backupBusy}
                        onClick={() => void runDayBackup()}
                      >
                        {backupBusy ? 'Бекап…' : 'Бекап зараз'}
                      </button>
                      <Link className="day-wizard-link" to={s.to} onClick={() => track('day_wizard.cta', { id: s.id })}>
                        {s.cta}
                      </Link>
                      {backupMsg && (
                        <span className="muted" style={{ fontSize: '0.8rem' }} data-testid="day-wizard-backup-msg">
                          {backupMsg}
                        </span>
                      )}
                    </div>
                  ) : (
                    <Link className="day-wizard-link" to={s.to} onClick={() => track('day_wizard.cta', { id: s.id })}>
                      {s.cta}
                    </Link>
                  )}
                </div>
              </label>
            </li>
          )
        })}
      </ol>
    </div>
  )
}
