import { createContext, useContext, useEffect, useState, useSyncExternalStore, type PropsWithChildren } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { createSessionStore } from './session'

const AuthContext = createContext<ReturnType<typeof createSessionStore> | null>(null)

export function AuthProvider({ children }: PropsWithChildren) {
  const client = useQueryClient()
  const [store] = useState(() => createSessionStore(client))
  const state = useSyncExternalStore(store.subscribe, store.snapshot)
  useEffect(() => {
    void store.restore()
    return store.dispose
  }, [store])

  useEffect(() => {
    if (!('info' in state)) return
    const expires = Date.parse(state.info.expires_at)
    const check = () => {
      if (Date.now() >= expires) void store.restore()
    }
    const timer = window.setTimeout(check, Math.max(0, expires - Date.now()))
    window.addEventListener('focus', check)
    return () => {
      window.clearTimeout(timer)
      window.removeEventListener('focus', check)
    }
  }, [state, store])
  return <AuthContext.Provider value={store}>{children}</AuthContext.Provider>
}

export function useAuth() {
  const store = useContext(AuthContext)
  if (!store) throw new Error('AuthProvider missing')
  const state = useSyncExternalStore(store.subscribe, store.snapshot)
  return { state, ...store }
}
