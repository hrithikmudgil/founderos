import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { notificationApi } from '@/api'
import type { AppNotification } from '@/api/types'

export const useNotificationStore = defineStore('notifications', () => {
  const items = ref<AppNotification[]>([])
  const loaded = ref(false)

  const unreadCount = computed(() => items.value.filter((n) => !n.read).length)

  async function load() {
    const list = await notificationApi.list()
    items.value = [...list].sort((a, b) => b.createdAt.localeCompare(a.createdAt))
    loaded.value = true
  }

  async function markRead(id: string) {
    await notificationApi.markRead(id)
    const n = items.value.find((x) => x.id === id)
    if (n) n.read = true
  }

  function clear() {
    items.value = []
    loaded.value = false
  }

  return { items, loaded, unreadCount, load, markRead, clear }
})
