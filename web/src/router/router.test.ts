import { beforeEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory } from 'vue-router'
import { buildRouter } from './index'
import { useAuthStore } from '@/stores/auth'

const user = (role: 'Founder' | 'Investor') => ({
  userId: 'u1',
  tenantId: 't1',
  email: 'a@example.com',
  displayName: 'A',
  role,
  createdAt: '2026-11-29T00:00:00Z',
})

describe('router guards', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('sends anonymous users to login with a redirect', async () => {
    const router = buildRouter(createMemoryHistory())
    await router.push('/notifications')
    expect(router.currentRoute.value.name).toBe('login')
    expect(router.currentRoute.value.query.redirect).toBe('/notifications')
  })

  it('lets signed-in users through and keeps them off the login page', async () => {
    useAuthStore().user = user('Founder')
    const router = buildRouter(createMemoryHistory())
    await router.push('/products/new')
    expect(router.currentRoute.value.name).toBe('product-new')
    await router.push('/login')
    expect(router.currentRoute.value.name).toBe('profile')
  })

  it('keeps non-founders away from add product', async () => {
    useAuthStore().user = user('Investor')
    const router = buildRouter(createMemoryHistory())
    await router.push('/products/new')
    expect(router.currentRoute.value.name).toBe('profile')
  })
})
