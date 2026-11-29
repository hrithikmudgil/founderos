<script setup lang="ts">
defineProps<{ message: string | null; correlationId?: string | null }>()
</script>

<template>
  <div v-if="message" role="alert" class="mb-4 rounded border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-800">
    {{ message }}
    <div v-if="correlationId" class="mt-1 text-xs text-red-600">Correlation id: {{ correlationId }}</div>
  </div>
</template>
