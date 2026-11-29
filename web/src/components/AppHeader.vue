<script setup lang="ts">
import { watch } from 'vue'
import { useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import { useNotificationStore } from '@/stores/notifications'

const auth = useAuthStore()
const notifications = useNotificationStore()
const router = useRouter()

// Load the unread count once per login; the notifications page refreshes it on demand.
watch(
  () => auth.isAuthenticated,
  (signedIn) => {
    if (signedIn && !notifications.loaded) notifications.load().catch(() => {})
  },
  { immediate: true },
)

function logout() {
  auth.logout()
  notifications.clear()
  router.push({ name: 'landing' })
}
</script>

<template>
  <header class="border-b border-slate-200 bg-white">
    <nav class="mx-auto flex max-w-3xl flex-wrap items-center gap-4 px-4 py-3 text-sm">
      <RouterLink to="/" class="font-semibold text-indigo-700">FounderOS</RouterLink>
      <template v-if="auth.isAuthenticated">
        <RouterLink to="/profile" class="hover:underline" active-class="font-medium">Profile</RouterLink>
        <RouterLink to="/products" class="hover:underline" active-class="font-medium">Products</RouterLink>
        <RouterLink to="/notifications" class="hover:underline" active-class="font-medium">
          Notifications
          <span
            v-if="notifications.unreadCount > 0"
            data-test="unread-badge"
            class="ml-1 rounded-full bg-indigo-600 px-2 text-xs text-white"
            >{{ notifications.unreadCount }}</span
          >
        </RouterLink>
        <span class="ml-auto text-slate-500">{{ auth.user?.displayName }} ({{ auth.user?.role }})</span>
        <button type="button" class="btn-secondary py-1" @click="logout">Log out</button>
      </template>
      <template v-else>
        <RouterLink to="/login" class="ml-auto hover:underline">Log in</RouterLink>
        <RouterLink to="/register" class="btn py-1">Sign up</RouterLink>
      </template>
    </nav>
  </header>
</template>
