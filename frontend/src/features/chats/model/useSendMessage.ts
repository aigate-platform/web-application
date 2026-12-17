import { useEffect, useRef, useState } from 'react'
import { App } from 'antd'
import { useChatGeneration } from './ChatGenerationProvider'
import { useModels } from './useModels'
import { running } from './generationStore'
import { available } from '../lib/generation'
import type { Choice, Send } from '../api/chatsApi'

export interface SendOptions {
  currentUserId: string
  chatId?: string
  canWrite: boolean
  loadingChat?: boolean
  activeRequestId?: string | null
  createChat?: () => Promise<string>
  fileIds?: Send['file_ids']
  skillIds?: Send['skill_ids']
}

export function useSendMessage(props: SendOptions) {
  const { currentUserId, chatId, canWrite, loadingChat, activeRequestId, createChat } = props
  const store = useChatGeneration()
  const models = useModels(currentUserId)
  const { message } = App.useApp()
  const id = chatId ?? ''
  const job = store.job(id)
  const [initial, setInitial] = useState<Choice>()
  const mounted = useRef(true)
  useEffect(() => {
    mounted.current = true
    return () => { mounted.current = false }
  }, [])
  useEffect(() => {
    if (id) store.resume(id, activeRequestId)
  }, [store, id, activeRequestId])
  const choice: Choice | undefined = (id ? store.choice(id) : initial) ??
    (models.data?.auto_available ? { mode: 'auto' } : undefined)
  const select = (value: Choice) => id ? store.choose(id, value) : setInitial(value)
  const busy = running(job) || (!!activeRequestId && !store.finished(activeRequestId))
  const writable = canWrite && !loadingChat && job?.phase !== 'denied'
  const ready = writable && !!(id || createChat) && !busy && !models.isError && available(models.data, choice)
  async function submit(text: string) {
    if (!ready || !choice || !text.trim()) return false
    const body = { text, model: choice, file_ids: [...(props.fileIds ?? [])], skill_ids: [...(props.skillIds ?? [])] }
    let target = id
    if (!target && createChat) {
      try {
        target = await createChat()
      } catch {
        if (mounted.current) void message.error('Не удалось создать чат')
        return false
      }
    }
    if (!target) return false
    store.choose(target, choice)
    return store.send(target, body, writable)
  }
  return { job, store, models, choice, select, busy, writable, ready, submit, id }
}
