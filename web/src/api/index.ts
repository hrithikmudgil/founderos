import { ApiClient } from './client'
import { normaliseLookups, normaliseNotifications } from './normalise'
import type {
  AppNotification,
  AuthResponse,
  Lookups,
  Me,
  Product,
  ProductCreate,
  ProfileResponse,
  ProfileUpdate,
  RegisterRequest,
} from './types'

export const API_BASE_URL = import.meta.env.VITE_API_BASE_URL || 'http://localhost:8080'

/** The one client the app uses. The auth store wires `onSessionExpired`. */
export const api = new ApiClient({ baseUrl: API_BASE_URL })

export const identityApi = {
  register: (body: RegisterRequest) => api.post<AuthResponse>('/api/identity/register', body, { anonymous: true }),
  login: (email: string, password: string) =>
    api.post<AuthResponse>('/api/identity/login', { email, password }, { anonymous: true }),
  me: () => api.get<Me>('/api/identity/me'),
  getProfile: () => api.get<ProfileResponse>('/api/identity/profile'),
  updateProfile: (body: ProfileUpdate) => api.put<ProfileResponse>('/api/identity/profile', body),
}

export const productApi = {
  lookups: async (): Promise<Lookups> => normaliseLookups(await api.get<unknown>('/api/lookups')),
  list: async (): Promise<Product[]> => {
    const raw = await api.get<unknown>('/api/products')
    if (Array.isArray(raw)) return raw as Product[]
    const items = (raw as { items?: unknown } | undefined)?.items
    return Array.isArray(items) ? (items as Product[]) : []
  },
  /** Pass one key per form so a double submit or a retry cannot create two products. */
  create: (body: ProductCreate, idempotencyKey?: string) =>
    api.post<Product>('/api/products', body, { idempotencyKey: idempotencyKey ?? true }),
}

export const notificationApi = {
  list: async (unreadOnly = false): Promise<AppNotification[]> =>
    normaliseNotifications(
      await api.get<unknown>('/api/notifications', { query: { unread: unreadOnly ? true : undefined } }),
    ),
  markRead: (id: string) => api.patch<void>(`/api/notifications/${encodeURIComponent(id)}/read`),
}
