type Props = {
  values: number[]
  width?: number
  height?: number
  stroke?: string
  fill?: string
  className?: string
}

/** Lightweight SVG sparkline (no chart library). */
export function Sparkline({
  values,
  width = 96,
  height = 28,
  stroke = 'var(--primary)',
  fill = 'color-mix(in srgb, var(--primary) 18%, transparent)',
  className,
}: Props) {
  if (!values.length) return null
  const min = Math.min(...values)
  const max = Math.max(...values)
  const span = max - min || 1
  const pad = 2
  const pts = values.map((v, i) => {
    const x = pad + (i / Math.max(1, values.length - 1)) * (width - pad * 2)
    const y = height - pad - ((v - min) / span) * (height - pad * 2)
    return [x, y] as const
  })
  const line = pts.map(([x, y], i) => `${i === 0 ? 'M' : 'L'}${x.toFixed(1)},${y.toFixed(1)}`).join(' ')
  const area = `${line} L${pts[pts.length - 1][0].toFixed(1)},${height - pad} L${pts[0][0].toFixed(1)},${height - pad} Z`

  return (
    <svg
      className={className || 'sparkline'}
      width={width}
      height={height}
      viewBox={`0 0 ${width} ${height}`}
      aria-hidden
      data-testid="sparkline"
    >
      <path d={area} fill={fill} stroke="none" />
      <path d={line} fill="none" stroke={stroke} strokeWidth="1.75" strokeLinejoin="round" />
    </svg>
  )
}
