import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { api } from '../../src/api/client'
import { clearCsrfToken, setCsrfToken } from '../../src/api/csrf'
import type { components } from '../../src/api/generated/schema'

const mock = vi.fn<typeof fetch>()
const date = '2030-01-01T00:00:00Z'
const session: components['schemas']['Session'] = {
  account: {
    user_id: 'test', display_name: 'Test', login: 'test', status: 'active', role: 'user',
    must_change_password: false, is_primary_admin: false, created_at: date, blocked_at: null,
  },
  expires_at: date, csrf_token: 'synthetic',
}

beforeEach(() => {
  vi.stubGlobal('location', { origin: 'https://ui.test' })
  vi.stubGlobal('fetch', mock)
  setCsrfToken('synthetic')
})

afterEach(() => {
  clearCsrfToken()
  mock.mockReset()
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

test('same-origin request without CSRF or redirects', async () => {
  mock.mockResolvedValue(Response.json(session))
  expect(await api.get('/auth/me')).toEqual(session)
  const [url, init] = mock.mock.calls[0]!
  expect(String(url)).toBe('https://ui.test/api/v1/auth/me')
  expect(init).toMatchObject({ method: 'GET', mode: 'same-origin', credentials: 'same-origin', redirect: 'error' })
  expect(new Headers(init?.headers).has('X-CSRF-Token')).toBe(false)
})

test('login uses JSON without CSRF', async () => {
  const body = { login: 'test', password: 'synthetic' }
  mock.mockResolvedValue(Response.json(session))
  await api.post('/auth/login', { body })
  const init = mock.mock.calls[0]![1]
  expect(init?.body).toBe(JSON.stringify(body))
  expect(new Headers(init?.headers).has('X-CSRF-Token')).toBe(false)
})

test('logout sends CSRF and handles 204', async () => {
  mock.mockResolvedValue(new Response(null, { status: 204 }))
  expect(await api.post('/auth/logout')).toBeUndefined()
  expect(new Headers(mock.mock.calls[0]![1]?.headers).get('X-CSRF-Token')).toBe('synthetic')
})

test('missing CSRF stops dispatch', async () => {
  clearCsrfToken()
  await expect(api.post('/auth/logout')).rejects.toMatchObject({ kind: 'csrf-missing' })
  expect(mock).not.toHaveBeenCalled()
})

test.each([401, 403])('preserve HTTP %i with public error', async status => {
  const dto = { code: 'TEST', message: 'Test', trace_id: 'test' }
  mock.mockResolvedValue(Response.json(dto, { status }))
  await expect(api.get('/auth/me')).rejects.toMatchObject({ kind: 'http', status, dto })
})

test('do not expose unexpected error details', async () => {
  mock.mockResolvedValue(Response.json({ details: 'private' }, { status: 403 }))
  await expect(api.get('/auth/me')).rejects.toMatchObject({ kind: 'http', status: 403, dto: undefined })
})

test.each([new Response('<html>'), new Response('{', { headers: { 'Content-Type': 'application/json' } }),
  Response.json({ ...session, account: { ...session.account, role: 'unknown' } })])(
  'reject invalid session responses', async response => {
    mock.mockResolvedValue(response)
    await expect(api.get('/auth/me')).rejects.toMatchObject({ kind: 'invalid-response' })
  })

test('mutation is not retried on transport failure', async () => {
  mock.mockRejectedValue(new TypeError())
  await expect(api.post('/auth/logout')).rejects.toMatchObject({ kind: 'network' })
  expect(mock).toHaveBeenCalledTimes(1)
})

test.each(['aborted', 'timeout'])('distinguish %s', async kind => {
  vi.useFakeTimers()
  mock.mockImplementation((_, init) => new Promise((_, reject) => {
    init?.signal?.addEventListener('abort', () => reject(new DOMException()))
  }))
  const controller = new AbortController()
  const request = api.get('/auth/me', { signal: controller.signal, timeoutMs: 100 })
  if (kind === 'aborted') controller.abort()
  else vi.advanceTimersByTime(100)
  await expect(request).rejects.toMatchObject({ kind })
  expect(vi.getTimerCount()).toBe(0)
})

test.each(['..', '../internal', '%2e%2e', '//example.test', 'a\\b'])('reject unsafe segment %s', async id => {
  await expect(api.get('/chats/{id}', { params: { path: { id } } })).rejects.toMatchObject({ kind: 'invalid-request' })
  expect(mock).not.toHaveBeenCalled()
})

test('encode parameters and reject redirects at fetch boundary', async () => {
  mock.mockRejectedValue(new TypeError())
  await expect(api.get('/chats/{id}/messages', {
    params: { path: { id: 'a b' }, query: { cursor: 'a&b' } },
  })).rejects.toMatchObject({ kind: 'network' })
  expect(String(mock.mock.calls[0]![0])).toBe('https://ui.test/api/v1/chats/a%20b/messages?cursor=a%26b')
})

test('runtime guard also protects untyped callers', async () => {
  for (const [fn, path, options] of [
    [api.get, '/auth/login', {}], [api.get, 'https://example.test', {}],
    [api.get, '/internal', {}], [api.get, '/chats/search', {}],
    [api.post, '/chats/{id}/messages', { params: { path: { id: 'test' } } }],
  ] as const) {
    await expect(Reflect.apply(fn, null, [path, options])).rejects.toMatchObject({ kind: 'invalid-request' })
  }
  expect(mock).not.toHaveBeenCalled()
})

test('contract header is sent exactly once with CSRF', async () => {
  mock.mockRejectedValue(new TypeError())
  await expect(api.post('/chats/{id}/messages', {
    params: { path: { id: 'test' } },
    headers: { 'Idempotency-Key': 'test-key' },
    body: { text: 'synthetic', model: { mode: 'auto' }, file_ids: [], skill_ids: [] },
  })).rejects.toMatchObject({ kind: 'network' })
  const headers = new Headers(mock.mock.calls[0]![1]?.headers)
  expect(headers.get('X-CSRF-Token')).toBe('synthetic')
  expect(headers.get('Idempotency-Key')).toBe('test-key')
  expect(mock).toHaveBeenCalledTimes(1)
})

test('multipart uses the browser boundary', async () => {
  mock.mockRejectedValue(new TypeError())
  await expect(api.post('/files', {
    body: { file: new Blob(['test']), metadata: { chat_id: 'test' } },
  })).rejects.toMatchObject({ kind: 'network' })
  const init = mock.mock.calls[0]![1]
  expect(init?.body).toBeInstanceOf(FormData)
  expect(new Headers(init?.headers).has('Content-Type')).toBe(false)
})

test('binary response is preserved', async () => {
  mock.mockResolvedValue(new Response('test', { headers: { 'Content-Type': 'application/octet-stream' } }))
  const file = await api.get('/files/{id}/download', { params: { path: { id: 'test' } } })
  expect(await file.text()).toBe('test')
})

test('reject extra session fields', async () => {
  mock.mockResolvedValue(Response.json({ ...session, extra: true }))
  await expect(api.get('/auth/me')).rejects.toMatchObject({ kind: 'invalid-response' })
})

test('already aborted signal never dispatches', async () => {
  await expect(api.get('/auth/me', { signal: AbortSignal.abort() })).rejects.toMatchObject({ kind: 'aborted' })
  expect(mock).not.toHaveBeenCalled()
})
