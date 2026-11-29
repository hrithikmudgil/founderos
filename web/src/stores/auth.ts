import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { api, identityApi } from '@/api'
import type { AuthResponse, Me, RegisterRequest } from '@/api/types'

/**
 * Session state. Tokens stay inside the API client, in memory only, so a page
 * reload logs the user out (web/README.md: no tokens in localStorage).
 */
export const useAuthStore = defineStore('auth', () => {
  const user = ref<Me | null>(null)
  const sessionExpired = ref(false)

  const isAuthenticated = computed(() => user.value !== null)

  api.setOnSessionExpired(() => {
    user.value = null
    sessionExpired.value = true
  })

  function accept(res: AuthResponse) {
    api.setTokens({ accessToken: res.accessToken, refreshToken: res.refreshToken })
    user.value = res.user
    sessionExpired.value = false
  }

  async function login(email: string, password: string) {
    accept(await identityApi.login(email, password))
  }

  async function register(body: RegisterRequest) {
    accept(await identityApi.register(body))
  }

  function logout() {
    api.setTokens(null)
    user.value = null
  }

  return { user, sessionExpired, isAuthenticated, login, register, logout }
})
