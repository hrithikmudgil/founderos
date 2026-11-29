<script setup lang="ts">
import { onMounted, ref } from 'vue'
import ErrorBanner from '@/components/ErrorBanner.vue'
import { productApi } from '@/api'
import type { LookupItem, Lookups, Product } from '@/api/types'
import { useFormErrors } from '@/lib/useFormErrors'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const errors = useFormErrors()
const products = ref<Product[]>([])
const lookups = ref<Lookups | null>(null)
const loading = ref(true)

/** Show lookup labels instead of codes; fall back to the code if lookups failed. */
const label = (list: LookupItem[] | undefined, code: string) => list?.find((x) => x.code === code)?.label ?? code

onMounted(async () => {
  productApi
    .lookups()
    .then((l) => (lookups.value = l))
    .catch(() => {})
  try {
    products.value = await productApi.list()
  } catch (err) {
    errors.capture(err)
  } finally {
    loading.value = false
  }
})
</script>

<template>
  <div class="space-y-4">
    <div class="flex items-center justify-between">
      <h1 class="text-xl font-semibold">My products</h1>
      <RouterLink v-if="auth.user?.role === 'Founder'" to="/products/new" class="btn">Add product</RouterLink>
    </div>
    <ErrorBanner :message="errors.message.value" :correlation-id="errors.correlationId.value" />
    <p v-if="loading" class="text-sm text-slate-500">Loading...</p>
    <p v-else-if="products.length === 0 && !errors.message.value" class="text-sm text-slate-600">No products yet.</p>
    <ul class="space-y-3">
      <li v-for="p in products" :key="p.id" class="card">
        <h2 class="font-medium">{{ p.name }}</h2>
        <p v-if="p.description" class="text-sm text-slate-600">{{ p.description }}</p>
        <p class="mt-2 text-xs text-slate-500">
          {{ label(lookups?.categories, p.category) }} · {{ label(lookups?.targetMarkets, p.targetMarket)
          }}<template v-if="p.goals?.length">
            · {{ p.goals.map((g) => label(lookups?.businessGoals, g)).join(', ') }}</template
          >
        </p>
      </li>
    </ul>
  </div>
</template>
