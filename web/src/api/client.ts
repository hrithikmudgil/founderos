import { ApiError, type ProblemDetails } from './problem'

/** Tokens returned by `/api/identity/login|register|refresh`. */
export interface TokenPair {
  accessToken: string
  refreshToken: string
}

export interface ApiClientOptions {
  baseUrl: string
  fetch?: typeof fetch
  /** Called after a refresh fails: the session is over (tokens already cleared). */
  onSessionExpired?: () => void
  /** Called whenever the tokens change (login, refresh, logout). */
  onTokens?: (tokens: TokenPair | null) => void
}

export interface RequestOptions {
  method?: string
  body?: unknown
  query?: Record<string, string | number | boolean | undefined>
  /** Do not attach the access token and do not try to refresh (login, register, refresh). */
  anonymous?: boolean
  /** Adds `Idempotency-Key` (POST requests that create things). `true` generates a key. */
  idempotencyKey?: string | true
}

const REFRESH_PATH = '/api/identity/refresh'

/**
 * Thin fetch wrapper for the gateway.
 *
 * - Tokens live in memory only (web/README.md: no localStorage).
 * - On a 401 the client refreshes once and retries. Concurrent 401s share a single
 *   in-flight refresh, because identity-profile rotates refresh tokens and treats a
 *   reused token as theft (it would log the user out everywhere).
 * - Error responses become `ApiError` with the problem+json body.
 */
export class ApiClient {
  private readonly baseUrl: string
  private readonly fetchFn: typeof fetch
  private tokens: TokenPair | null = null
  private refreshing: Promise<boolean> | null = null

  constructor(private readonly options: ApiClientOptions) {
    this.baseUrl = options.baseUrl.replace(/\/+$/, '')
    this.fetchFn = options.fetch ?? ((...args) => globalThis.fetch(...args))
  }

  get accessToken(): string | null {
    return this.tokens?.accessToken ?? null
  }

  get hasRefreshToken(): boolean {
    return !!this.tokens?.refreshToken
  }

  setOnSessionExpired(handler: (() => void) | undefined): void {
    this.options.onSessionExpired = handler
  }

  setTokens(tokens: TokenPair | null): void {
    this.tokens = tokens ? { accessToken: tokens.accessToken, refreshToken: tokens.refreshToken } : null
    this.options.onTokens?.(this.tokens)
  }

  get<T>(path: string, options: Omit<RequestOptions, 'method' | 'body'> = {}): Promise<T> {
    return this.request<T>(path, { ...options, method: 'GET' })
  }

  post<T>(path: string, body?: unknown, options: Omit<RequestOptions, 'method' | 'body'> = {}): Promise<T> {
    return this.request<T>(path, { ...options, method: 'POST', body })
  }

  put<T>(path: string, body?: unknown, options: Omit<RequestOptions, 'method' | 'body'> = {}): Promise<T> {
    return this.request<T>(path, { ...options, method: 'PUT', body })
  }

  patch<T>(path: string, body?: unknown, options: Omit<RequestOptions, 'method' | 'body'> = {}): Promise<T> {
    return this.request<T>(path, { ...options, method: 'PATCH', body })
  }

  async request<T>(path: string, options: RequestOptions = {}): Promise<T> {
    // One key per logical request, so a retry after refresh is the same request to the server.
    const idempotencyKey = options.idempotencyKey === true ? newIdempotencyKey() : options.idempotencyKey
    const resolved = { ...options, idempotencyKey }

    let response = await this.send(path, resolved)
    if (response.status === 401 && !options.anonymous && this.hasRefreshToken) {
      if (await this.refresh()) {
        response = await this.send(path, resolved)
      }
    }
    return this.read<T>(response)
  }

  /** Refresh the token pair. Concurrent callers share one request. Returns false if the session ended. */
  refresh(): Promise<boolean> {
    if (!this.refreshing) {
      this.refreshing = this.doRefresh().finally(() => {
        this.refreshing = null
      })
    }
    return this.refreshing
  }

  private async doRefresh(): Promise<boolean> {
    const refreshToken = this.tokens?.refreshToken
    if (!refreshToken) return false
    try {
      const response = await this.send(REFRESH_PATH, { method: 'POST', body: { refreshToken }, anonymous: true })
      if (!response.ok) throw await toError(response)
      const pair = (await response.json()) as TokenPair
      this.setTokens(pair)
      return true
    } catch (err) {
      // Network errors keep the tokens (the user may retry); a rejected refresh ends the session.
      if (err instanceof ApiError && err.status !== 0 && err.status < 500) {
        this.setTokens(null)
        this.options.onSessionExpired?.()
      }
      return false
    }
  }

  private async send(path: string, options: RequestOptions): Promise<Response> {
    const headers: Record<string, string> = { Accept: 'application/json, application/problem+json' }
    if (options.body !== undefined) headers['Content-Type'] = 'application/json'
    if (!options.anonymous && this.tokens) headers.Authorization = `Bearer ${this.tokens.accessToken}`
    if (typeof options.idempotencyKey === 'string') headers['Idempotency-Key'] = options.idempotencyKey

    try {
      return await this.fetchFn(this.url(path, options.query), {
        method: options.method ?? 'GET',
        headers,
        body: options.body === undefined ? undefined : JSON.stringify(options.body),
      })
    } catch (err) {
      throw new ApiError(0, { title: 'Network error', detail: err instanceof Error ? err.message : String(err) })
    }
  }

  private url(path: string, query?: RequestOptions['query']): string {
    let url = this.baseUrl + (path.startsWith('/') ? path : `/${path}`)
    if (query) {
      const params = new URLSearchParams()
      for (const [key, value] of Object.entries(query)) {
        if (value !== undefined) params.set(key, String(value))
      }
      const qs = params.toString()
      if (qs) url += `?${qs}`
    }
    return url
  }

  private async read<T>(response: Response): Promise<T> {
    if (!response.ok) throw await toError(response)
    if (response.status === 204) return undefined as T
    const text = await response.text()
    return (text ? JSON.parse(text) : undefined) as T
  }
}

async function toError(response: Response): Promise<ApiError> {
  let problem: ProblemDetails = { status: response.status, title: response.statusText || undefined }
  try {
    const text = await response.text()
    if (text) problem = { ...problem, ...(JSON.parse(text) as ProblemDetails) }
  } catch {
    // Not JSON (for example a proxy error page): keep the status only.
  }
  return new ApiError(response.status, problem, response.headers.get('X-Correlation-Id') ?? undefined)
}

export function newIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') return crypto.randomUUID()
  return `${Date.now().toString(16)}-${Math.random().toString(16).slice(2)}`
}
