/** RFC 7807 problem details as returned by the gateway and every service. */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  correlationId?: string
  /** Validation failures: field name -> messages (for example `founder.stage`). */
  errors?: Record<string, string[]>
}

export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails
  readonly correlationId?: string

  constructor(status: number, problem: ProblemDetails, correlationId?: string) {
    super(problem.detail || problem.title || `Request failed with status ${status}`)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
    this.correlationId = problem.correlationId ?? correlationId
  }

  /** Field errors keyed by field name, with the first message for each. */
  get fieldErrors(): Record<string, string> {
    const out: Record<string, string> = {}
    for (const [key, messages] of Object.entries(this.problem.errors ?? {})) {
      if (messages && messages.length > 0) out[normaliseKey(key)] = messages[0]
    }
    return out
  }
}

/** ASP.NET may send `Founder.Stage` or `founder.stage`; compare in camelCase per segment. */
function normaliseKey(key: string): string {
  return key
    .split('.')
    .map((part) => (part ? part[0].toLowerCase() + part.slice(1) : part))
    .join('.')
}

/** Human message for any thrown value (for banners). */
export function errorMessage(err: unknown): string {
  if (err instanceof ApiError) {
    if (err.status === 0) return 'Cannot reach the server. Is the gateway running?'
    if (err.status === 502 || err.status === 503 || err.status === 504)
      return 'This part of FounderOS is not available right now. Please try again later.'
    if (err.status === 429) return 'Too many requests. Please wait a minute and try again.'
    return err.message
  }
  if (err instanceof Error) return err.message
  return 'Something went wrong.'
}
