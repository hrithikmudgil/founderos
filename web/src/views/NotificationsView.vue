<script setup lang="ts">
import { onMounted, ref } from 'vue'
import ErrorBanner from '@/components/ErrorBanner.vue'
import { useFormErrors } from '@/lib/useFormErrors'
import { useNotificationStore } from '@/stores/notifications'

const store = useNotificationStore()
const errors = useFormErrors()
const loading = ref(true)

async function load() {
  errors.reset()
  loading.value = true
  try {
    await store.load()
  } catch (err) {
    errors.capture(err)
  } finally {
    loading.value = false
  }
}

async function markRead(id: string) {
  try {
    await store.markRead(id)
  } catch (err) {
    errors.capture(err)
  }
}

onMounted(load)

const when = (iso: string) => (iso ? new Date(iso).toLocaleString() : '')
</script>

<template>
  <div class="space-y-4">
    <div class="flex items-center justify-between">
      <h1 class="text-xl font-semibold">Notifications</h1>
      <button type="button" class="btn-secondary" @click="load">Refresh</button>
    </div>
    <ErrorBanner :message="errors.message.value" :correlation-id="errors.correlationId.value" />
    <p v-if="loading && !store.loaded" class="text-sm text-slate-500">Loading...</p>
    <p v-else-if="store.items.length === 0 && !errors.message.value" class="text-sm text-slate-600">
      No notifications yet.
    </p>
    <ul class="space-y-3">
      <li
        v-for="n in store.items"
        :key="n.id"
        class="card"
        :class="n.read ? 'opacity-70' : 'border-indigo-300'"
        data-test="notification"
      >
        <div class="flex items-start justify-between gap-4">
          <div>
            <h2 class="font-medium">{{ n.title }}</h2>
            <p class="text-sm text-slate-700">{{ n.body }}</p>
            <p class="mt-1 text-xs text-slate-500">{{ when(n.createdAt) }}</p>
          </div>
          <button v-if="!n.read" type="button" class="btn-secondary py-1 text-xs" @click="markRead(n.id)">
            Mark as read
          </button>
        </div>
      </li>
    </ul>
  </div>
</template>
