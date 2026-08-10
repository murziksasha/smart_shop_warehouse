import './SimpleChart.css'

export type ChartPoint = { label: string; value: number }

type Props = {
  data: ChartPoint[]
  height?: number
  valueFormat?: (n: number) => string
  title?: string
}

/** Lightweight bar chart for reports (no external lib). */
export function SimpleBarChart({ data, height = 160, valueFormat, title }: Props) {
  if (!data.length) {
    return <div className="simple-chart empty muted">Немає даних для графіка</div>
  }
  const max = Math.max(...data.map((d) => d.value), 1)
  const fmt = valueFormat || ((n: number) => String(Math.round(n)))

  return (
    <div className="simple-chart" data-testid="simple-chart">
      {title && <div className="simple-chart-title">{title}</div>}
      <div className="simple-chart-bars" style={{ height }}>
        {data.map((d) => {
          const h = Math.max(4, (d.value / max) * 100)
          return (
            <div key={d.label} className="simple-chart-col" title={`${d.label}: ${fmt(d.value)}`}>
              <div className="simple-chart-bar-wrap">
                <div className="simple-chart-bar" style={{ height: `${h}%` }} />
              </div>
              <div className="simple-chart-label">{d.label}</div>
            </div>
          )
        })}
      </div>
    </div>
  )
}

type LineProps = {
  data: ChartPoint[]
  height?: number
  valueFormat?: (n: number) => string
  title?: string
}

export function SimpleLineChart({ data, height = 140, valueFormat, title }: LineProps) {
  if (data.length < 2) {
    return <div className="simple-chart empty muted">Недостатньо точок</div>
  }
  const w = 480
  const h = height
  const pad = 16
  const max = Math.max(...data.map((d) => d.value), 1)
  const min = Math.min(...data.map((d) => d.value), 0)
  const span = max - min || 1
  const pts = data.map((d, i) => {
    const x = pad + (i / (data.length - 1)) * (w - pad * 2)
    const y = pad + (1 - (d.value - min) / span) * (h - pad * 2)
    return { x, y, ...d }
  })
  const path = pts.map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x},${p.y}`).join(' ')
  const fmt = valueFormat || ((n: number) => String(Math.round(n)))

  return (
    <div className="simple-chart" data-testid="simple-line-chart">
      {title && <div className="simple-chart-title">{title}</div>}
      <svg viewBox={`0 0 ${w} ${h}`} className="simple-line-svg" role="img" aria-label={title || 'Графік'}>
        <path d={path} fill="none" stroke="var(--primary)" strokeWidth="2.5" strokeLinejoin="round" />
        {pts.map((p) => (
          <circle key={p.label} cx={p.x} cy={p.y} r="3.5" fill="var(--primary)">
            <title>{`${p.label}: ${fmt(p.value)}`}</title>
          </circle>
        ))}
      </svg>
      <div className="simple-line-legend muted">
        {data[0]?.label} → {data[data.length - 1]?.label} · max {fmt(max)}
      </div>
    </div>
  )
}
