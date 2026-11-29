<script setup lang="ts">
import { ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import ErrorBanner from '@/components/ErrorBanner.vue'
import { ApiError } from '@/api/problem'
import { useFormErrors } from '@/lib/useFormErrors'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const router = useRouter()
const route = useRoute()
const errors = useFormErrors()

const email = ref('')
const password = ref('')
const busy = ref(false)

async function submit() {
  errors.reset()
  busy.value = true
  try {
    await auth.login(email.value.trim(), password.value)
    const redirect = typeof route.query.redirect === 'string' ? route.query.redirect : '/profile'
    await router.push(redirect.startsWith('/') ? redirect : '/profile')
  } catch (err) {
    errors.capture(err)
    if (err instanceof ApiError && err.status === 401) errors.message.value = 'Wrong e-mail or password.'
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="card mx-auto max-w-md">
    <h1 class="mb-4 text-xl font-semibold">Log in</h1>
    <p v-if="auth.sessionExpired" class="mb-4 text-sm text-amber-700">Your session ended. Please log in again.</p>
    <ErrorBanner :message="errors.message.value" :correlation-id="errors.correlationId.value" />
    <form class="space-y-4" @submit.prevent="submit">
      <label class="label"
        >E-mail
        <input v-model="email" name="email" type="email" required autocomplete="email" class="input" />
      </label>
      <label class="label"
        >Password
        <input
          v-model="password"
          name="password"
          type="password"
          required
          autocomplete="current-password"
          class="input"
        />
      </label>
      <button type="submit" class="btn w-full justify-center" :disabled="busy">
        {{ busy ? 'Logging in...' : 'Log in' }}
      </button>
    </form>
    <p class="mt-4 text-sm text-slate-600">
      No account? <RouterLink to="/register" class="text-indigo-700 hover:underline">Sign up</RouterLink>
    </p>
  </div>
</template>
