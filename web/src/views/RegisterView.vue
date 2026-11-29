<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import ErrorBanner from '@/components/ErrorBanner.vue'
import { ApiError } from '@/api/problem'
import type { Role } from '@/api/types'
import { useFormErrors } from '@/lib/useFormErrors'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const router = useRouter()
const errors = useFormErrors()

const roles: { value: Role; label: string; hint: string }[] = [
  { value: 'Founder', label: 'Founder', hint: 'I am building a product' },
  { value: 'Investor', label: 'Investor', hint: 'I invest in startups' },
  { value: 'Mentor', label: 'Mentor', hint: 'I give structured feedback' },
]

const form = reactive({ displayName: '', email: '', password: '', role: 'Founder' as Role })
const busy = ref(false)

async function submit() {
  errors.reset()
  busy.value = true
  try {
    await auth.register({
      displayName: form.displayName.trim(),
      email: form.email.trim(),
      password: form.password,
      role: form.role,
    })
    await router.push({ name: 'profile' })
  } catch (err) {
    errors.capture(err)
    if (err instanceof ApiError && err.status === 409) errors.fields.value.email = 'This e-mail is already registered.'
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="card mx-auto max-w-md">
    <h1 class="mb-4 text-xl font-semibold">Create an account</h1>
    <ErrorBanner :message="errors.message.value" :correlation-id="errors.correlationId.value" />
    <form class="space-y-4" @submit.prevent="submit">
      <label class="label"
        >Name
        <input v-model="form.displayName" name="displayName" required maxlength="100" class="input" />
        <span v-if="errors.fields.value.displayName" class="field-error">{{ errors.fields.value.displayName }}</span>
      </label>
      <label class="label"
        >E-mail
        <input v-model="form.email" name="email" type="email" required autocomplete="email" class="input" />
        <span v-if="errors.fields.value.email" class="field-error">{{ errors.fields.value.email }}</span>
      </label>
      <label class="label"
        >Password (8 to 128 characters)
        <input
          v-model="form.password"
          name="password"
          type="password"
          required
          minlength="8"
          maxlength="128"
          autocomplete="new-password"
          class="input"
        />
        <span v-if="errors.fields.value.password" class="field-error">{{ errors.fields.value.password }}</span>
      </label>
      <fieldset>
        <legend class="label">I am a</legend>
        <div class="mt-1 space-y-1">
          <label v-for="r in roles" :key="r.value" class="flex items-center gap-2 text-sm">
            <input v-model="form.role" type="radio" name="role" :value="r.value" />
            <span class="font-medium">{{ r.label }}</span>
            <span class="text-slate-500">{{ r.hint }}</span>
          </label>
        </div>
      </fieldset>
      <button type="submit" class="btn w-full justify-center" :disabled="busy">
        {{ busy ? 'Creating account...' : 'Sign up' }}
      </button>
    </form>
    <p class="mt-4 text-sm text-slate-600">
      Already registered? <RouterLink to="/login" class="text-indigo-700 hover:underline">Log in</RouterLink>
    </p>
  </div>
</template>
