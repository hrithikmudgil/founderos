import type { ProfileResponse, ProfileUpdate, Role, Stage } from '@/api/types'

/** Flat, string-based form model; lists are edited as comma-separated text. */
export interface ProfileForm {
  displayName: string
  city: string
  bio: string
  startupName: string
  sector: string
  stage: Stage | ''
  // Number inputs: Vue's v-model gives a number once the user types, '' when empty.
  teamSize: string | number
  offers: string
  asks: string
  sectors: string
  stages: Stage[]
  ticketMin: string | number
  ticketMax: string | number
  geographies: string
}

export function emptyProfileForm(): ProfileForm {
  return {
    displayName: '',
    city: '',
    bio: '',
    startupName: '',
    sector: '',
    stage: '',
    teamSize: '',
    offers: '',
    asks: '',
    sectors: '',
    stages: [],
    ticketMin: '',
    ticketMax: '',
    geographies: '',
  }
}

export function splitList(text: string): string[] {
  return text
    .split(',')
    .map((s) => s.trim())
    .filter((s) => s.length > 0)
}

const joinList = (items: string[] | null | undefined) => (items ?? []).join(', ')
const textOrNull = (s: string) => (s.trim() === '' ? null : s.trim())
const numberOrNull = (v: string | number) => {
  if (typeof v === 'number') return Number.isFinite(v) ? v : null
  const t = v.trim()
  if (t === '') return null
  const n = Number(t)
  return Number.isFinite(n) ? n : Number.NaN // NaN reaches the server and comes back as a 400 on that field
}

export function profileToForm(p: ProfileResponse): ProfileForm {
  const form = emptyProfileForm()
  form.displayName = p.displayName ?? ''
  form.city = p.city ?? ''
  form.bio = p.bio ?? ''
  if (p.founder) {
    form.startupName = p.founder.startupName ?? ''
    form.sector = p.founder.sector ?? ''
    form.stage = p.founder.stage ?? ''
    form.teamSize = p.founder.teamSize == null ? '' : String(p.founder.teamSize)
    form.offers = joinList(p.founder.offers)
    form.asks = joinList(p.founder.asks)
  }
  if (p.investor) {
    form.sectors = joinList(p.investor.sectors)
    form.stages = [...(p.investor.stages ?? [])]
    form.ticketMin = p.investor.ticketMin == null ? '' : String(p.investor.ticketMin)
    form.ticketMax = p.investor.ticketMax == null ? '' : String(p.investor.ticketMax)
    form.geographies = joinList(p.investor.geographies)
  }
  return form
}

/** Builds the `PUT /api/identity/profile` body. Only the caller's role section is sent. */
export function formToUpdate(role: Role, f: ProfileForm): ProfileUpdate {
  const update: ProfileUpdate = {
    displayName: f.displayName.trim() || undefined,
    city: textOrNull(f.city),
    bio: textOrNull(f.bio),
  }
  if (role === 'Founder') {
    update.founder = {
      startupName: textOrNull(f.startupName),
      sector: textOrNull(f.sector),
      stage: f.stage === '' ? null : f.stage,
      teamSize: numberOrNull(f.teamSize),
      offers: splitList(f.offers),
      asks: splitList(f.asks),
    }
  } else if (role === 'Investor') {
    update.investor = {
      sectors: splitList(f.sectors),
      stages: [...f.stages],
      ticketMin: numberOrNull(f.ticketMin),
      ticketMax: numberOrNull(f.ticketMax),
      geographies: splitList(f.geographies),
    }
  }
  return update
}
