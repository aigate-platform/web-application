import type { components } from './generated/schema'

type ErrorDto = components['schemas']['Error']
type Failure = 'http' | 'network' | 'timeout' | 'aborted' | 'invalid-response'
  | 'invalid-request' | 'csrf-missing'

export class ApiError extends Error {
  constructor(
    readonly kind: Failure,
    readonly status?: number,
    readonly dto?: ErrorDto,
  ) {
    super(kind)
    this.name = 'ApiError'
  }
}

export function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function text(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0
}

export function isPublicError(value: unknown): value is ErrorDto {
  return isRecord(value) && text(value.code) && text(value.message) && text(value.trace_id)
    && (value.request_id === undefined || text(value.request_id))
    && Object.keys(value).every(key => ['code', 'message', 'trace_id', 'request_id'].includes(key))
}

function onlyKeys<T>(value: object, keys: (keyof T)[]) {
  return Object.keys(value).every(key => keys.some(allowed => allowed === key))
}

function timestamp(value: unknown) {
  return text(value) && /^\d{4}-\d\d-\d\dT/.test(value) && Number.isFinite(Date.parse(value))
}

export function isSession(value: unknown): value is components['schemas']['Session'] {
  if (!isRecord(value) || !text(value.csrf_token) || !value.csrf_token.trim() || /[\r\n]/.test(value.csrf_token) || !timestamp(value.expires_at)) return false
  if (!onlyKeys<components['schemas']['Session']>(value, ['account', 'csrf_token', 'expires_at'])) return false
  const a = value.account
  return isRecord(a) && onlyKeys<components['schemas']['Account']>(a, [
    'user_id', 'login', 'display_name', 'role', 'status', 'is_primary_admin',
    'must_change_password', 'created_at', 'blocked_at',
  ]) && text(a.user_id) && text(a.login) && a.login.length <= 256
    && text(a.display_name) && a.display_name.length <= 256
    && (a.role === 'administrator' || a.role === 'moderator' || a.role === 'user')
    && (a.status === 'active' || a.status === 'blocked' || a.status === 'deleted')
    && typeof a.is_primary_admin === 'boolean' && typeof a.must_change_password === 'boolean'
    && timestamp(a.created_at) && (a.blocked_at === null || timestamp(a.blocked_at))
}
