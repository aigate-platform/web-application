import { QueryClient } from '@tanstack/react-query'
import { setSessionErrorHandler } from '../../../api/client'
import { clearCsrfToken, setCsrfToken } from '../../../api/csrf'
import { ApiError } from '../../../api/errors'
import { authApi, type Session, type Login, type PasswordChange } from '../api/authApi'

type Info = Omit<Session, 'csrf_token'>
type State = { status: 'checking' | 'error' | 'logout-error' }
  | { status: 'anonymous'; signedOut: boolean }
  | { status: 'required' | 'authenticated'; info: Info }

export function sessionInfo(session: Session): Info | null {
  const { account, expires_at } = session
  if (account.status !== 'active' || Date.parse(expires_at) <= Date.now()) return null
  return { account, expires_at }
}

export function createSessionStore(client: QueryClient) {
  let state: State = { status: 'checking' }
  let version = 0
  let busy = false
  const listeners = new Set<() => void>()

  function publish(next: State) {
    state = next
    listeners.forEach(listener => listener())
  }

  function reset() {
    version++
    setSessionErrorHandler()
    clearCsrfToken()
    client.clear()
  }

  function end(signedOut = false) {
    reset()
    publish({ status: 'anonymous', signedOut })
  }

  function accept(info: Info | null) {
    if (!info) return end()
    const current = version
    setSessionErrorHandler(error => {
      if (current !== version || busy) return
      if (error.status === 401) end()
      else if (['CSRF_INVALID', 'PASSWORD_CHANGE_REQUIRED'].includes(error.dto?.code ?? '')) void restore()
    })
    publish({ status: info.account.must_change_password ? 'required' : 'authenticated', info })
  }

  async function restore() {
    if (busy) return
    reset()
    const current = version
    publish({ status: 'checking' })
    try {
      const info = await client.fetchQuery({
        queryKey: ['session'],
        retry: false,
        networkMode: 'always',
        queryFn: async ({ signal }) => {
          const session = await authApi.getMe(signal)
          if (current !== version || signal.aborted) return null
          const data = sessionInfo(session)
          if (data) setCsrfToken(session.csrf_token)
          return data
        },
      })
      if (current === version) accept(info)
    } catch (error) {
      if (current !== version) return
      if (error instanceof ApiError && error.status === 401) end()
      else publish({ status: 'error' })
    }
  }

  async function submit(action: () => Promise<Session | void>, logout = false) {
    if (busy) return
    busy = true
    const current = version
    if (logout) publish({ status: 'checking' })
    try {
      const session = await action()
      if (current !== version) return
      if (!session) return end(true)
      const info = sessionInfo(session)
      if (!info) throw new ApiError('http', 403)
      reset()
      setCsrfToken(session.csrf_token)
      client.setQueryData(['session'], info)
      accept(info)
      return true
    } catch (error) {
      if (current !== version) return
      if (error instanceof ApiError && error.status === 401 && (logout ||
          (state.status !== 'anonymous' && error.dto?.code !== 'INVALID_CREDENTIALS'))) {
        return end(logout)
      }
      if (logout) {
        client.clear()
        publish({ status: 'logout-error' })
        return
      }
      if (error instanceof ApiError && error.dto?.code === 'CSRF_INVALID') {
        busy = false
        return restore()
      }
      throw error
    } finally {
      busy = false
    }
  }

  return {
    subscribe(listener: () => void) {
      listeners.add(listener)
      return () => listeners.delete(listener)
    },
    snapshot: () => state,
    restore,
    dispose: reset,
    login: async (values: Login) => { await submit(() => authApi.login(values)) },
    changePassword: (values: PasswordChange) => submit(() => authApi.changePassword(values)),
    logout: () => submit(authApi.logout, true),
  }
}
