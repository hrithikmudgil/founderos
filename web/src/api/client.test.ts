import { describe, expect, it, vi } from 'vitest'
import { ApiClient } from './client'
import { ApiError } from './problem'

type Handler = (url: string, init: RequestInit) => Response | Promise<Response>

function json(status: number, body: unknown, headers: Record<string, string> = {}): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json', ...headers },
  })
}

function client(handler: Handler, onSessionExpired = vi.fn()) {
  const calls: { url: string; init: RequestInit }[] = []
  const fetch = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
    calls.push({ url, init: init ?? {} })
    return handler(url, init ?? {})
  }) as unknown as typeof globalThis.fetch
  const api = new ApiClient({ baseUrl: 'http://gw:8080/', fetch, onSessionExpired })
  return { api, calls, onSessionExpired }
}

async function failure(p: Promise<unknown>): Promise<ApiError> {
  try {
    await p
  } catch (e) {
    return e as ApiError
  }
  throw new Error('expected the request to fail')
}

const header = (init: RequestInit, name: string) => (init.headers as Record<string, string>)[name]

describe('ApiClient', () => {
  it('sends the bearer token and JSON body to the gateway URL', async () => {
    const { api, calls } = client(() => json(200, { ok: true }))
    api.setTokens({ accessToken: 'a1', refreshToken: 'r1' })

    const res = await api.put<{ ok: boolean }>('/api/identity/profile', { city: 'Rohtak' })

    expect(res).toEqual({ ok: true })
    expect(calls[0].url).toBe('http://gw:8080/api/identity/profile')
    expect(calls[0].init.method).toBe('PUT')
    expect(header(calls[0].init, 'Authorization')).toBe('Bearer a1')
    expect(header(calls[0].init, 'Content-Type')).toBe('application/json')
    expect(calls[0].init.body).toBe('{"city":"Rohtak"}')
  })

  it('does not send the token on anonymous calls', async () => {
    const { api, calls } = client(() => json(200, {}))
    api.setTokens({ accessToken: 'a1', refreshToken: 'r1' })
    await api.post('/api/identity/login', { email: 'x', password: 'y' }, { anonymous: true })
    expect(header(calls[0].init, 'Authorization')).toBeUndefined()
  })

  it('builds query strings and skips undefined values', async () => {
    const { api, calls } = client(() => json(200, []))
    await api.get('/api/notifications', { query: { unread: true, page: undefined } })
    expect(calls[0].url).toBe('http://gw:8080/api/notifications?unread=true')
  })

  it('turns problem+json into ApiError with field errors', async () => {
    const { api } = client(() =>
      json(400, {
        title: 'One or more validation errors occurred.',
        status: 400,
        correlationId: 'c-1',
        errors: { 'Founder.Stage': ['Unknown stage.'], email: ['Required.'] },
      }),
    )
    const err = await failure(api.post('/api/x', {}))
    expect(err).toBeInstanceOf(ApiError)
    expect(err.status).toBe(400)
    expect(err.correlationId).toBe('c-1')
    expect(err.fieldErrors).toEqual({ 'founder.stage': 'Unknown stage.', email: 'Required.' })
  })

  it('reports network failures as status 0', async () => {
    const { api } = client(() => {
      throw new TypeError('Failed to fetch')
    })
    const err = await failure(api.get('/api/x'))
    expect(err).toBeInstanceOf(ApiError)
    expect(err.status).toBe(0)
  })

  it('refreshes on 401 and retries with the new token', async () => {
    const { api, calls } = client((url, init) => {
      if (url.endsWith('/api/identity/refresh')) return json(200, { accessToken: 'a2', refreshToken: 'r2' })
      return header(init, 'Authorization') === 'Bearer a2' ? json(200, { me: 1 }) : json(401, { status: 401 })
    })
    api.setTokens({ accessToken: 'a1', refreshToken: 'r1' })

    expect(await api.get('/api/identity/me')).toEqual({ me: 1 })
    expect(calls.map((c) => c.url.replace('http://gw:8080', ''))).toEqual([
      '/api/identity/me',
      '/api/identity/refresh',
      '/api/identity/me',
    ])
    expect(JSON.parse(String(calls[1].init.body))).toEqual({ refreshToken: 'r1' })
    expect(header(calls[1].init, 'Authorization')).toBeUndefined()
    expect(api.accessToken).toBe('a2')
  })

  it('shares one in-flight refresh between concurrent 401s', async () => {
    let refreshCalls = 0
    let release!: () => void
    const gate = new Promise<void>((r) => (release = r))
    const { api } = client(async (url, init) => {
      if (url.endsWith('/refresh')) {
        refreshCalls++
        await gate
        return json(200, { accessToken: 'a2', refreshToken: 'r2' })
      }
      return header(init, 'Authorization') === 'Bearer a2' ? json(200, url) : json(401, {})
    })
    api.setTokens({ accessToken: 'a1', refreshToken: 'r1' })

    const all = Promise.all([api.get('/api/a'), api.get('/api/b'), api.get('/api/c')])
    await new Promise((r) => setTimeout(r, 0))
    release()

    expect(await all).toEqual(['http://gw:8080/api/a', 'http://gw:8080/api/b', 'http://gw:8080/api/c'])
    expect(refreshCalls).toBe(1)
  })

  it('ends the session when the refresh is rejected', async () => {
    const { api, onSessionExpired } = client((url) =>
      url.endsWith('/refresh') ? json(401, { status: 401 }) : json(401, { status: 401, title: 'Unauthorized' }),
    )
    api.setTokens({ accessToken: 'a1', refreshToken: 'r1' })

    const err = await failure(api.get('/api/identity/me'))
    expect(err).toBeInstanceOf(ApiError)
    expect(err.status).toBe(401)
    expect(api.accessToken).toBeNull()
    expect(onSessionExpired).toHaveBeenCalledTimes(1)
  })

  it('does not refresh anonymous calls (a wrong password stays a 401)', async () => {
    const { api, calls } = client(() => json(401, { status: 401 }))
    api.setTokens({ accessToken: 'a1', refreshToken: 'r1' })
    await expect(api.post('/api/identity/login', {}, { anonymous: true })).rejects.toBeInstanceOf(ApiError)
    expect(calls).toHaveLength(1)
  })

  it('keeps the same Idempotency-Key when retrying after a refresh', async () => {
    const { api, calls } = client((url, init) => {
      if (url.endsWith('/refresh')) return json(200, { accessToken: 'a2', refreshToken: 'r2' })
      return header(init, 'Authorization') === 'Bearer a2' ? json(201, { id: 'p1' }) : json(401, {})
    })
    api.setTokens({ accessToken: 'a1', refreshToken: 'r1' })

    await api.post('/api/products', { name: 'x' }, { idempotencyKey: true })
    const keys = calls.filter((c) => c.url.endsWith('/api/products')).map((c) => header(c.init, 'Idempotency-Key'))
    expect(keys).toHaveLength(2)
    expect(keys[0]).toBeTruthy()
    expect(keys[0]).toBe(keys[1])
  })

  it('returns undefined for 204 responses', async () => {
    const { api } = client(() => new Response(null, { status: 204 }))
    expect(await api.patch('/api/notifications/1/read')).toBeUndefined()
  })
})
