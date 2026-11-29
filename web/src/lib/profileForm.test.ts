import { describe, expect, it } from 'vitest'
import type { ProfileResponse } from '@/api/types'
import { emptyProfileForm, formToUpdate, profileToForm, splitList } from './profileForm'

const founderProfile: ProfileResponse = {
  userId: 'u1',
  role: 'Founder',
  displayName: 'Asha Verma',
  city: 'Rohtak',
  bio: null,
  founder: {
    startupName: 'AgriSense',
    sector: 'AgriTech',
    stage: 'mvp',
    teamSize: 4,
    offers: ['IoT hardware'],
    asks: ['Backend development', 'GST compliance'],
  },
  investor: null,
  completeness: 88,
  updatedAt: '2026-11-29T10:00:00Z',
}

describe('profile form', () => {
  it('splits comma-separated lists and drops blanks', () => {
    expect(splitList(' a, b ,, c ,')).toEqual(['a', 'b', 'c'])
    expect(splitList('')).toEqual([])
  })

  it('round-trips a founder profile', () => {
    const form = profileToForm(founderProfile)
    expect(form.asks).toBe('Backend development, GST compliance')
    expect(form.teamSize).toBe('4')
    expect(formToUpdate('Founder', form)).toEqual({
      displayName: 'Asha Verma',
      city: 'Rohtak',
      bio: null,
      founder: founderProfile.founder,
    })
  })

  it('sends only the investor section for investors', () => {
    const form = { ...emptyProfileForm(), sectors: 'FinTech, AgriTech', stages: ['seed' as const], ticketMin: '2500000' }
    const update = formToUpdate('Investor', form)
    expect(update.founder).toBeUndefined()
    expect(update.investor).toEqual({
      sectors: ['FinTech', 'AgriTech'],
      stages: ['seed'],
      ticketMin: 2500000,
      ticketMax: null,
      geographies: [],
    })
  })

  it('accepts numbers from number inputs', () => {
    const form = { ...emptyProfileForm(), teamSize: 4, ticketMin: 0, ticketMax: '' }
    expect(formToUpdate('Founder', form).founder?.teamSize).toBe(4)
    expect(formToUpdate('Investor', form).investor).toMatchObject({ ticketMin: 0, ticketMax: null })
  })

  it('sends only common fields for mentors and omits an empty name', () => {
    const update = formToUpdate('Mentor', { ...emptyProfileForm(), bio: '  Ten years in SaaS  ' })
    expect(update).toEqual({ displayName: undefined, city: null, bio: 'Ten years in SaaS' })
  })
})
