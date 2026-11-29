import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory } from 'vue-router'
import { buildRouter } from '@/router'
import { api } from '@/api'
import LoginView from './LoginView.vue'

function respond(status: number, body: unknown) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

describe('LoginView', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    api.setTokens(null)
  })

  async function setup(fetchImpl: (url: string) => Response) {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => fetchImpl(String(url))))
    setActivePinia(createPinia())
    const router = buildRouter(createMemoryHistory())
    await router.push('/login?redirect=/notifications')
    const wrapper = mount(LoginView, { global: { plugins: [router] } })
    await wrapper.find('input[name=email]').setValue('asha@example.com')
    await wrapper.find('input[name=password]').setValue('correct-horse')
    return { wrapper, router }
  }

  it('logs in through the gateway and follows the redirect', async () => {
    const { wrapper, router } = await setup((url) => {
      expect(url).toBe('http://localhost:8080/api/identity/login')
      return respond(200, {
        accessToken: 'a1',
        refreshToken: 'r1',
        expiresIn: 900,
        tokenType: 'Bearer',
        user: { userId: 'u1', tenantId: 't1', email: 'asha@example.com', displayName: 'Asha', role: 'Founder', createdAt: '' },
      })
    })
    await wrapper.find('form').trigger('submit')
    await flushPromises()
    expect(api.accessToken).toBe('a1')
    await vi.waitFor(() => expect(router.currentRoute.value.fullPath).toBe('/notifications'))
  })

  it('shows a plain message on a wrong password', async () => {
    const { wrapper } = await setup(() => respond(401, { status: 401, title: 'Unauthorized' }))
    await wrapper.find('form').trigger('submit')
    await flushPromises()
    expect(wrapper.get('[role=alert]').text()).toContain('Wrong e-mail or password.')
  })
})
