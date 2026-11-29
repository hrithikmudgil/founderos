import { ref } from 'vue'
import { ApiError, errorMessage } from '@/api/problem'

/** Banner message plus per-field messages from a problem+json 400. */
export function useFormErrors() {
  const message = ref<string | null>(null)
  const correlationId = ref<string | null>(null)
  const fields = ref<Record<string, string>>({})

  function reset() {
    message.value = null
    correlationId.value = null
    fields.value = {}
  }

  function capture(err: unknown) {
    message.value = errorMessage(err)
    correlationId.value = err instanceof ApiError ? (err.correlationId ?? null) : null
    fields.value = err instanceof ApiError ? err.fieldErrors : {}
  }

  return { message, correlationId, fields, reset, capture }
}
