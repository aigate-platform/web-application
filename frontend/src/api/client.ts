import { getCsrfToken } from './csrf'
import { ApiError, isPublicError, isRecord, isSession } from './errors'
import { routes } from './generated/routes'
import type { Args, Method, Path, Result } from './types'

// Capture the handler at dispatch so a previous session cannot invalidate a newer one.
let onSessionError: ((error: ApiError) => void) | undefined
export function setSessionErrorHandler(handler?: (error: ApiError) => void) {
  onSessionError = handler
}

const defaultTimeoutMs = 30_000
interface Rule {
  headers: readonly string[]
  query: readonly string[]
  required: readonly string[]
  status: number
  format?: string
  body?: string
  fields?: readonly string[]
}

const registry = new Map<string, Rule>(routes)

interface RequestOptions {
  params?: { path?: Record<string, string>; query?: Record<string, unknown> }
  headers?: Record<string, string>
  body?: unknown
  timeoutMs?: number
  signal?: AbortSignal
}

function invalid(): never {
  throw new ApiError('invalid-request')
}

function makeUrl(path: string, rule: Rule, params: RequestOptions['params'] = {}) {
  const values = params.path ?? {}
  const resolved = path.replace(/\{(\w+)\}/g, (_, key: string) => {
    const value = values[key]
    if (typeof value !== 'string' || !value.trim() || /^\.{1,2}$|[\\/%?#\x00-\x1f]/.test(value)) invalid()
    return encodeURIComponent(value)
  })
  const query = params.query ?? {}
  if (rule.required.some(key => query[key] == null)) invalid()
  const url = new URL('/api/v1' + resolved, location.origin)
  for (const [key, value] of Object.entries(query)) {
    if (!rule.query.includes(key)) invalid()
    if (value !== undefined) url.searchParams.set(key, String(value))
  }
  return url
}

function prepare(rule: Rule, options: RequestOptions) {
  const headers = new Headers()
  for (const key of rule.headers) {
    const csrf = key === 'X-CSRF-Token'
    const value = csrf ? getCsrfToken() : options.headers?.[key]
    if (!value && csrf) throw new ApiError('csrf-missing')
    if (!value?.trim() || /[\r\n]/.test(value) || (!csrf && value.length > 128)) invalid()
    headers.set(key, value)
  }
  const input = options.body
  if (!rule.body) {
    if (input !== undefined) invalid()
    return { headers }
  }
  if (!isRecord(input) || rule.fields?.some(key => input[key] === undefined)) invalid()
  if (rule.body === 'multipart/form-data') {
    if (!(input.file instanceof Blob)) invalid()
    const body = new FormData()
    body.set('file', input.file)
    if (input.metadata !== undefined) {
      body.set('metadata', new Blob([JSON.stringify(input.metadata)], { type: 'application/json' }))
    }
    return { headers, body }
  }
  headers.set('Content-Type', rule.body)
  return { headers, body: JSON.stringify(input) }
}

async function read(response: Response, rule: Rule, path: string): Promise<unknown> {
  const { status } = response
  const format = response.headers.get('Content-Type')?.split(';')[0]?.trim().toLowerCase()
  if (!response.ok) {
    const data: unknown = format === 'application/json' ? await response.json().catch(() => undefined) : undefined
    throw new ApiError('http', status, isPublicError(data) ? data : undefined)
  }
  if (status !== rule.status) throw new ApiError('invalid-response', status)
  if (status === 204) return
  if (format !== rule.format) throw new ApiError('invalid-response', status)
  if (format === 'application/octet-stream') return response.blob()
  if (format === 'text/plain') return response.text()
  const data: unknown = await response.json()
  if (path.startsWith('/auth/') ? !isSession(data) : data == null) {
    throw new ApiError('invalid-response', status)
  }
  return data
}

function method<M extends Method>(verb: M) {
  function request<P extends Path<M>>(path: P, ...args: Args<M, NoInfer<P>>): Promise<Result<M, P>>
  async function request(path: string, options: RequestOptions = {}): Promise<unknown> {
    const method = verb.toUpperCase()
    const rule = registry.get(method + ' ' + path)
    const timeout = options.timeoutMs ?? defaultTimeoutMs
    if (typeof path !== 'string' || !rule || !Number.isInteger(timeout) || timeout <= 0 || timeout > 2_147_483_647) invalid()
    let url: URL
    let init: RequestInit
    try {
      url = makeUrl(path, rule, options.params)
      init = prepare(rule, options)
    } catch (error) {
      if (error instanceof ApiError) throw error
      invalid()
    }
    const notify = onSessionError
    const controller = new AbortController()
    const cancel = () => controller.abort('aborted')
    const signal = options.signal
    if (signal?.aborted) throw new ApiError('aborted')
    signal?.addEventListener('abort', cancel, { once: true })
    const timer = setTimeout(() => controller.abort('timeout'), timeout)
    try {
      const transport = import.meta.env.DEV && import.meta.env.MODE === 'mock'
        ? (await import('../app/dev/authMock')).mockFetch
        : fetch
      const response = await transport(url, {
        ...init, method, signal: controller.signal,
        mode: 'same-origin', credentials: 'same-origin', redirect: 'error', cache: 'no-store',
      })
      return await read(response, rule, path)
    } catch (error) {
      if (controller.signal.aborted) {
        throw new ApiError(controller.signal.reason === 'timeout' ? 'timeout' : 'aborted')
      }
      if (error instanceof ApiError) {
        if (!path.startsWith('/auth/') && (error.status === 401 || error.status === 403)) notify?.(error)
        throw error
      }
      throw new ApiError(error instanceof SyntaxError ? 'invalid-response' : 'network')
    } finally {
      clearTimeout(timer)
      signal?.removeEventListener('abort', cancel)
    }
  }
  return request
}

export const api = {
  get: method('get'),
  post: method('post'),
  patch: method('patch'),
  put: method('put'),
  delete: method('delete'),
}
