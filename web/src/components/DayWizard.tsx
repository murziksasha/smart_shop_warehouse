import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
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
    body: 'На касі: «Z / Закрити». За потреби закрийте фіскальну зміну Checkbox у Налаштуваннях.',
    to: '/pos',
    cta: 'Закрити зміну →',
  },
  {
    id: 'backup',
    title: 'Бекап',
    body: 'Зробіть резервну копію БД (особливо перед оновленням). Перевірка цілісності — у restore.',
    to: '/settings',
    cta: 'Бекап →',
  },
]

const STORAGE = 'sft_day_wizard'

export function DayWizard() {
  const [open, setOpen] = useState(() => localStorage.getItem(STORAGE + '_hide') !== '1')
  const [done, setDone] = useState<Record<string, boolean>>(() => {
    try {
      return JSON.parse(localStorage.getItem(STORAGE) || '{}')
    } catch {
      return {}
    }
  })
  const [openShifts, setOpenShifts] = useState<number | null>(null)

  useEffect(() => {
    api<any>('/api/reports/day-close')
      .then((d) => setOpenShifts(Number(d?.openShifts ?? 0)))
      .catch(() => setOpenShifts(null))
  }, [])

  const progress = useMemo(() => {
    const required = STEPS.filter((s) => !s.optional)
    const doneReq = required.filter((s) => done[s.id]).length
    return { doneReq, totalReq: required.length, pct: Math.round((doneReq / required.length) * 100) }
  }, [done])

  function toggle(id: StepId) {
    setDone((prev) => {
      const next = { ...prev, [id]: !prev[id] }
      localStorage.setItem(STORAGE, JSON.stringify(next))
      return next
    })
  }

  function reset() {
    setDone({})
    localStorage.removeItem(STORAGE)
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
    <div className="day-wizard card">
      <div className="day-wizard-head">
        <div>
          <strong>День магазину</strong>
          <div className="muted" style={{ fontSize: '0.85rem' }}>
            5 кроків · прогрес {progress.doneReq}/{progress.totalReq}
            {openShifts != null ? ` · відкритих змін: ${openShifts}` : ''}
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

      <ol className="day-wizard-steps">
        {STEPS.map((s, i) => {
          const isDone = !!done[s.id]
          return (
            <li key={s.id} className={isDone ? 'done' : ''}>
              <label className="day-wizard-check">
                <input type="checkbox" checked={isDone} onChange={() => toggle(s.id)} />
                <span className="day-wizard-num">{i + 1}</span>
                <div>
                  <div className="day-wizard-title">
                    {s.title}
                    {s.optional && <span className="muted"> · опційно</span>}
                  </div>
                  <div className="muted" style={{ fontSize: '0.85rem' }}>
                    {s.body}
                  </div>
                  <Link className="day-wizard-link" to={s.to}>
                    {s.cta}
                  </Link>
                </div>
              </label>
            </li>
          )
        })}
      </ol>
    </div>
  )
}
