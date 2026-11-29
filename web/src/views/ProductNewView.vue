<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import ErrorBanner from '@/components/ErrorBanner.vue'
import { newIdempotencyKey } from '@/api/client'
import { productApi } from '@/api'
import { ApiError } from '@/api/problem'
import type { Lookups } from '@/api/types'
import { useFormErrors } from '@/lib/useFormErrors'

const router = useRouter()
const errors = useFormErrors()

const lookups = ref<Lookups | null>(null)
const form = reactive({ name: '', description: '', category: '', targetMarket: '', goals: [] as string[] })
const busy = ref(false)
// One key per form: a double submit or a retry after token refresh cannot create two products.
let idempotencyKey = newIdempotencyKey()

onMounted(async () => {
  try {
    lookups.value = await productApi.lookups()
  } catch (err) {
    errors.capture(err)
  }
})

async function submit() {
  errors.reset()
  busy.value = true
  try {
    await productApi.create(
      {
        name: form.name.trim(),
        description: form.description.trim(),
        category: form.category,
        targetMarket: form.targetMarket,
        goals: [...form.goals],
      },
      idempotencyKey,
    )
    idempotencyKey = newIdempotencyKey()
    await router.push({ name: 'products' })
  } catch (err) {
    errors.capture(err)
    // A 4xx created nothing, so the corrected form gets a new key (product-feedback answers 422
    // to a reused key with a different body). Network errors and 5xx keep the key for a safe retry.
    if (err instanceof ApiError && err.status >= 400 && err.status < 500) idempotencyKey = newIdempotencyKey()
  } finally {
    busy.value = false
  }
}

const fe = (key: string) => errors.fields.value[key]
</script>

<template>
  <div class="card">
    <h1 class="mb-4 text-xl font-semibold">Add your product</h1>
    <ErrorBanner :message="errors.message.value" :correlation-id="errors.correlationId.value" />
    <form class="space-y-4" @submit.prevent="submit">
      <label class="label"
        >Product name <input v-model="form.name" name="name" required maxlength="120" class="input" />
        <span v-if="fe('name')" class="field-error">{{ fe('name') }}</span>
      </label>
      <label class="label"
        >Description
        <textarea v-model="form.description" name="description" rows="4" maxlength="2000" class="input" />
        <span v-if="fe('description')" class="field-error">{{ fe('description') }}</span>
      </label>
      <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <label class="label"
          >Category
          <select v-model="form.category" name="category" required class="input">
            <option value="" disabled>Choose a category</option>
            <option v-for="c in lookups?.categories ?? []" :key="c.code" :value="c.code">{{ c.label }}</option>
          </select>
          <span v-if="fe('category')" class="field-error">{{ fe('category') }}</span>
        </label>
        <label class="label"
          >Target market
          <select v-model="form.targetMarket" name="targetMarket" required class="input">
            <option value="" disabled>Choose a target market</option>
            <option v-for="m in lookups?.targetMarkets ?? []" :key="m.code" :value="m.code">{{ m.label }}</option>
          </select>
          <span v-if="fe('targetMarket')" class="field-error">{{ fe('targetMarket') }}</span>
        </label>
      </div>
      <label class="label"
        >Business goals (up to 5; hold Ctrl or Cmd to choose several)
        <select v-model="form.goals" name="goals" multiple size="5" class="input">
          <option v-for="g in lookups?.businessGoals ?? []" :key="g.code" :value="g.code">{{ g.label }}</option>
        </select>
        <span v-if="fe('goals')" class="field-error">{{ fe('goals') }}</span>
      </label>
      <button type="submit" class="btn" :disabled="busy || !lookups">
        {{ busy ? 'Saving...' : 'Add product' }}
      </button>
    </form>
  </div>
</template>
