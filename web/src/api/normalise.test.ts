import { describe, expect, it } from 'vitest'
import { ApiError, errorMessage } from './problem'
import { normaliseLookups, normaliseNotifications, toLookupItem } from './normalise'

describe('lookups', () => {
  it('accepts strings and several object shapes', () => {
    expect(toLookupItem('AgriTech')).toEqual({ code: 'AgriTech', label: 'AgriTech' })
    expect(toLookupItem({ code: 'agri', label: 'AgriTech' })).toEqual({ code: 'agri', label: 'AgriTech' })
    expect(toLookupItem({ id: 3, name: 'B2B' })).toEqual({ code: '3', label: 'B2B' })
    expect(toLookupItem({ value: 'grow' })).toEqual({ code: 'grow', label: 'grow' })
    expect(toLookupItem(null)).toBeNull()
    expect(toLookupItem('')).toBeNull()
  })

  it('fills every list and defaults missing ones to empty', () => {
    const l = normaliseLookups({ categories: ['SaaS', { code: 'agri', label: 'AgriTech' }], goals: ['Raise seed'] })
    expect(l.categories).toHaveLength(2)
    expect(l.businessGoals).toEqual([{ code: 'Raise seed', label: 'Raise seed' }])
    expect(l.targetMarkets).toEqual([])
    expect(normaliseLookups(undefined).perspectives).toEqual([])
  })
})

describe('notifications', () => {
  it('accepts an array or { items } and derives read state', () => {
    const raw = [
      { id: 'n1', type: 'welcome', title: 'Welcome', body: 'Hi', createdAt: '2026-11-29T10:00:00Z', readAt: null },
      { id: 'n2', title: 'Read one', message: 'm', createdAt: '2026-11-29T09:00:00Z', readAt: '2026-11-29T09:05:00Z' },
      { id: 'n3', isRead: true },
    ]
    const a = normaliseNotifications(raw)
    expect(a.map((n) => n.read)).toEqual([false, true, true])
    expect(a[1].body).toBe('m')
    expect(a[2].title).toBe('Notification')
    expect(normaliseNotifications({ items: raw })).toEqual(a)
    expect(normaliseNotifications('nope')).toEqual([])
  })
})

describe('errorMessage', () => {
  it('explains network, rate-limit and upstream failures', () => {
    expect(errorMessage(new ApiError(0, {}))).toMatch(/gateway running/)
    expect(errorMessage(new ApiError(429, { title: 'Too Many Requests' }))).toMatch(/wait a minute/)
    expect(errorMessage(new ApiError(502, { title: 'Bad Gateway' }))).toMatch(/not available/)
    expect(errorMessage(new ApiError(400, { title: 'Invalid', detail: 'Stage is unknown.' }))).toBe('Stage is unknown.')
  })
})
