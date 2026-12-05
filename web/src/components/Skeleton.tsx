import './Skeleton.css'

export function Skeleton({
  height = 16,
  width = '100%',
  className = '',
}: {
  height?: number | string
  width?: number | string
  className?: string
}) {
  return (
    <div
      className={`skeleton ${className}`.trim()}
      style={{ height, width }}
      aria-hidden
    />
  )
}

export function PageSkeleton({ rows = 5 }: { rows?: number }) {
  return (
    <div className="page-skeleton">
      <Skeleton height={28} width="40%" />
      <Skeleton height={14} width="55%" />
      <div className="page-skeleton-cards">
        {Array.from({ length: 4 }).map((_, i) => (
          <Skeleton key={i} height={88} />
        ))}
      </div>
      {Array.from({ length: rows }).map((_, i) => (
        <Skeleton key={`r-${i}`} height={40} />
      ))}
    </div>
  )
}
