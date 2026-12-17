import { createContext, useContext, useEffect, useState, useSyncExternalStore, type PropsWithChildren } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { createGenerationStore } from './generationStore'

const Context = createContext<ReturnType<typeof createGenerationStore> | null>(null)

export function ChatGenerationProvider({ children, user }: PropsWithChildren<{ user: string }>) {
  const client = useQueryClient()
  const [store] = useState(() => createGenerationStore(client, user))
  useEffect(() => store.dispose, [store])
  return <Context.Provider value={store}>{children}</Context.Provider>
}

export function useChatGeneration() {
  const store = useContext(Context)
  if (!store) throw new Error('ChatGenerationProvider missing')
  useSyncExternalStore(store.subscribe, store.snapshot)
  return store
}
