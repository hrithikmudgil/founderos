// Shapes of the gateway API used by the web shell.
// identity-profile: services/identity-profile/README.md (A-02).
// product-feedback: services/product-feedback/README.md (A-04).
// notification was not merged when A-08 was written; its expected shape is in
// web/README.md and normalised in api/normalise.ts.

export type Role = 'Founder' | 'Investor' | 'Mentor'

export const STAGES = ['idea', 'mvp', 'pre-seed', 'seed', 'series-a', 'series-b', 'growth'] as const
export type Stage = (typeof STAGES)[number]

export interface Me {
  userId: string
  tenantId: string
  email: string
  displayName: string
  role: Role
  createdAt: string
}

export interface AuthResponse {
  accessToken: string
  refreshToken: string
  expiresIn: number
  tokenType: 'Bearer'
  user: Me
}

export interface RegisterRequest {
  email: string
  password: string
  displayName: string
  role: Role
}

export interface FounderProfile {
  startupName: string | null
  sector: string | null
  stage: Stage | null
  teamSize: number | null
  offers: string[]
  asks: string[]
}

export interface InvestorProfile {
  sectors: string[]
  stages: Stage[]
  ticketMin: number | null
  ticketMax: number | null
  geographies: string[]
}

export interface ProfileUpdate {
  displayName?: string
  city: string | null
  bio: string | null
  founder?: FounderProfile
  investor?: InvestorProfile
}

export interface ProfileResponse {
  userId: string
  role: Role
  displayName: string
  city: string | null
  bio: string | null
  founder: FounderProfile | null
  investor: InvestorProfile | null
  completeness: number
  updatedAt: string
}

export interface LookupItem {
  code: string
  label: string
}

export interface Lookups {
  categories: LookupItem[]
  targetMarkets: LookupItem[]
  businessGoals: LookupItem[]
  perspectives: LookupItem[]
}

export interface ProductCreate {
  name: string
  description: string
  category: string
  targetMarket: string
  goals: string[]
}

export interface Product extends ProductCreate {
  id: string
  ownerId?: string
  tagline?: string | null
  websiteUrl?: string | null
  createdAt?: string
  updatedAt?: string
}

export interface AppNotification {
  id: string
  type: string
  title: string
  body: string
  createdAt: string
  read: boolean
}
