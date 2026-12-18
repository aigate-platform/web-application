import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { QueryClient } from '@tanstack/react-query'
import { createMock } from '../../src/app/dev/authMock'
import { createSessionStore } from '../../src/features/auth/model/session'
import { getCsrfToken } from '../../src/api/csrf'
import { api } from '../../src/api/client'

const login = { login: 'demo_user', password: 'Demo-Access-2026' }
const first = { login: 'demo_first', password: 'First-Access-2026-01' }

const client = new QueryClient()
let store: ReturnType<typeof createSessionStore>
let transport = vi.fn(createMock())

beforeEach(() => {
  transport = vi.fn(createMock())
  vi.stubGlobal('location', { origin: 'https://ui.test' })
  vi.stubGlobal('fetch', transport)
  store = createSessionStore(client)
})

afterEach(() => {
  store.dispose()
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

test.each(['user', 'mod', 'admin'])('restore %s without caching credentials', async role => {
  await store.restore()
  expect(store.snapshot().status).toBe('anonymous')
  await store.login({ ...login, login: 'demo_' + role })
  const before = store.snapshot()
  expect(before.status).toBe('authenticated')
  await store.restore()
  expect(store.snapshot()).toEqual(before)
  const cached = JSON.stringify(client.getQueryData(['session']))
  expect(cached).not.toContain('csrf_token')
  expect(cached).not.toContain(login.password)
  expect(client.getMutationCache().getAll()).toHaveLength(0)
  await store.logout()
  expect(store.snapshot().status).toBe('anonymous')
  expect(getCsrfToken()).toBeUndefined()
  expect(client.getQueryCache().getAll()).toHaveLength(0)
})

test('temporary credential requires change and rotates CSRF', async () => {
  await store.login(first)
  const token = getCsrfToken()
  expect(store.snapshot().status).toBe('required')
  await store.restore()
  expect(store.snapshot().status).toBe('required')
  await expect(store.changePassword({ current_password: 'wrong', new_password: '123456789012' }))
    .rejects.toMatchObject({ status: 401, dto: { code: 'INVALID_CREDENTIALS' } })
  await store.changePassword({ current_password: first.password, new_password: '123456789012' })
  expect(store.snapshot().status).toBe('authenticated')
  expect(getCsrfToken()).not.toBe(token)
  await store.logout()
  await store.login({ ...first, password: '123456789012' })
  expect(store.snapshot().status).toBe('authenticated')
})

test('can leave before password change', async () => {
  await store.login(first)
  await store.logout()
  expect(store.snapshot().status).toBe('anonymous')
})

test('invalid credentials and blocked accounts cannot enter', async () => {
  await store.restore()
  await expect(store.login({ ...login, password: 'wrong' })).rejects.toMatchObject({ status: 401 })
  await expect(store.login({ ...login, login: 'demo_blocked' })).rejects.toMatchObject({ status: 403 })
  expect(store.snapshot().status).toBe('anonymous')
})

test('logout failure is explicit and retryable', async () => {
  await store.login(login)
  transport.mockRejectedValueOnce(new TypeError())
  await store.logout()
  expect(store.snapshot().status).toBe('logout-error')
  await store.logout()
  expect(store.snapshot().status).toBe('anonymous')
})

test('network failure is not absence of session', async () => {
  transport.mockRejectedValueOnce(new TypeError())
  await store.restore()
  expect(store.snapshot().status).toBe('error')
})

test('ignore late restoration after disposal', async () => {
  await store.login(login)
  const response = await transport(new URL('https://ui.test/api/v1/auth/me'), { method: 'GET' })
  let resolve!: (value: Response) => void
  transport.mockImplementationOnce(() => new Promise(r => { resolve = r }))
  const pending = store.restore()
  store.dispose()
  resolve(response)
  await pending
  expect(getCsrfToken()).toBeUndefined()
  expect(client.getQueryData(['session'])).toBeUndefined()
})

test('expired server session clears user and CSRF', async () => {
  await store.login(login)
  transport.mockResolvedValueOnce(Response.json({}, { status: 401 }))
  await expect(api.get('/chats')).rejects.toMatchObject({ status: 401 })
  expect(store.snapshot().status).toBe('anonymous')
  expect(getCsrfToken()).toBeUndefined()
})

test('mock never forwards unknown routes', async () => {
  await store.login(login)
  await expect(api.get('/me/quotas')).rejects.toMatchObject({ kind: 'network' })
  expect(store.snapshot().status).toBe('authenticated')
})

test('late 401 from previous session cannot invalidate a new login', async () => {
  await store.login(login)
  let resolve!: (value: Response) => void
  transport.mockImplementationOnce(() => new Promise(r => { resolve = r }))
  const old = api.get('/chats')
  await store.logout()
  await store.login({ ...login, login: 'demo_admin' })
  resolve(Response.json({}, { status: 401 }))
  await expect(old).rejects.toMatchObject({ status: 401 })
  expect(store.snapshot()).toMatchObject({ status: 'authenticated', info: { account: { role: 'administrator' } } })
})

test('coalesce double submit and expire at seven days without renewal', async () => {
  vi.useFakeTimers()
  await Promise.all([store.login(login), store.login(login)])
  expect(transport).toHaveBeenCalledTimes(1)
  vi.setSystemTime(Date.now() + 604800000)
  await store.restore()
  expect(store.snapshot().status).toBe('anonymous')
  expect(getCsrfToken()).toBeUndefined()
})

test.each(['user', 'mod', 'admin', 'primary'])('voluntary password change for %s', async role => {
  const credentials = { ...login, login: 'demo_' + role }
  await store.login(credentials)
  const token = getCsrfToken()
  const newPassword = 'Test-only-123'
  const change = { current_password: login.password, new_password: newPassword }
  await expect(store.changePassword({ ...change, current_password: 'wrong' }))
    .rejects.toMatchObject({ status: 401, dto: { code: 'INVALID_CREDENTIALS' } })
  expect(getCsrfToken()).toBe(token)
  expect(store.snapshot().status).toBe('authenticated')
  const count = transport.mock.calls.length
  await Promise.all([store.changePassword(change), store.changePassword(change)])
  expect(transport).toHaveBeenCalledTimes(count + 1)
  expect(getCsrfToken()).not.toBe(token)
  expect(store.snapshot()).toMatchObject({
    status: 'authenticated',
    info: { account: { login: credentials.login, is_primary_admin: role === 'primary' } },
  })
  expect(JSON.stringify(client.getQueryData(['session']))).not.toContain(newPassword)
  await store.logout()
  await expect(store.login(credentials)).rejects.toMatchObject({ status: 401 })
  await store.login({ ...credentials, password: newPassword })
  expect(store.snapshot().status).toBe('authenticated')
})
