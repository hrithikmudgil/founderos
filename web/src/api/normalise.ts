import type { AppNotification, LookupItem, Lookups } from './types'

type Raw = Record<string, unknown>

const isObject = (v: unknown): v is Raw => typeof v === 'object' && v !== null && !Array.isArray(v)

const str = (v: unknown): string | undefined =>
  typeof v === 'string' ? v : typeof v === 'number' ? String(v) : undefined

/** Accepts `"AgriTech"`, `{ code, label }`, `{ id, name }` or `{ value, label }`. */
export function toLookupItem(raw: unknown): LookupItem | null {
  if (typeof raw === 'string') return raw ? { code: raw, label: raw } : null
  if (!isObject(raw)) return null
  const code = str(raw.code) ?? str(raw.value) ?? str(raw.id) ?? str(raw.key)
  const label = str(raw.label) ?? str(raw.name) ?? str(raw.title) ?? code
  return code && label ? { code, label } : null
}

function list(raw: unknown): LookupItem[] {
  if (!Array.isArray(raw)) return []
  return raw.map(toLookupItem).filter((x): x is LookupItem => x !== null)
}

/**
 * `GET /api/lookups` is owned by product-feedback (A-04). Accept the expected camelCase
 * object and a few close variants so the shell works while A-04 settles its shape.
 */
export function normaliseLookups(raw: unknown): Lookups {
  const r = isObject(raw) ? raw : {}
  return {
    categories: list(r.categories ?? r.productCategories),
    targetMarkets: list(r.targetMarkets ?? r.markets),
    businessGoals: list(r.businessGoals ?? r.goals),
    perspectives: list(r.perspectives),
  }
}

/** `GET /api/notifications` (A-05): accepts a bare array or `{ items: [...] }`. */
export function normaliseNotifications(raw: unknown): AppNotification[] {
  const items = Array.isArray(raw) ? raw : isObject(raw) && Array.isArray(raw.items) ? raw.items : []
  return items.filter(isObject).map((n) => ({
    id: str(n.id) ?? '',
    type: str(n.type) ?? str(n.kind) ?? 'info',
    title: str(n.title) ?? str(n.subject) ?? 'Notification',
    body: str(n.body) ?? str(n.message) ?? str(n.text) ?? '',
    createdAt: str(n.createdAt) ?? '',
    read: n.read === true || n.isRead === true || (n.readAt !== undefined && n.readAt !== null),
  }))
}
