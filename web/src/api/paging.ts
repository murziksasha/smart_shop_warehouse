import { api } from './client'

export type PageResult<T> = {
  items: T[]
  total: number
  skip: number
  take: number
}

export type PageParams = {
  q?: string
  skip?: number
  take?: number
  sort?: string
  dir?: 'asc' | 'desc'
  [key: string]: string | number | boolean | undefined
}

export async function fetchPage<T>(path: string, params: PageParams = {}): Promise<PageResult<T>> {
  const qs = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) {
    if (v === undefined || v === null || v === '') continue
    qs.set(k, String(v))
  }
  const q = qs.toString()
  return api<PageResult<T>>(`${path}${q ? `?${q}` : ''}`)
}
