import { useEffect } from 'react'
import { useQuery } from '@tanstack/react-query'
import { filesApi } from '../../files/api/filesApi'
import { inScope, validate } from '../../files/lib/files'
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
  projectId?: string | null
  skillIds?: Send['skill_ids']
}

export function useSendMessage(props: SendOptions) {
  const { currentUserId, chatId, canWrite, loadingChat, activeRequestId, createChat } = props
  const store = useChatGeneration()
  const models = useModels(currentUserId)
  const drafts = store.drafts
  const id = chatId ?? ''
  const job = store.job(id)
  const draft = drafts.get(id)
  const settings = useQuery({
    queryKey: ['clientSettings', currentUserId],
    queryFn: ({ signal }) => filesApi.settings(signal),
    enabled: canWrite && !loadingChat, staleTime: 60_000, retry: false,
  })
  useEffect(() => {
    if (id && !loadingChat && !canWrite && draft.pending) drafts.clear(id)
    if (id) store.resume(id, activeRequestId)
  }, [store, id, activeRequestId, loadingChat, canWrite, draft, drafts])
  const choice: Choice | undefined = store.choice(id) ??
    (models.data?.auto_available ? { mode: 'auto' } : undefined)
  const select = (value: Choice) => store.choose(id, value)
  const busy = !!draft.pending || running(job) || (!!activeRequestId && !store.finished(activeRequestId))
  const writable = canWrite && !loadingChat && job?.phase !== 'denied'
  const modelReady = writable && !!(id || createChat) && !busy && !models.isError && available(models.data, choice)
  const limits = settings.isError ? undefined : settings.data
  const filesError = limits && draft.items.length ?
    validate(draft.items.flatMap(i => i.file ? [i.file] : []), draft.items.filter(i => i.info).length, limits) : undefined
  const ready = modelReady && !filesError && (!draft.items.length || (!!limits &&
    draft.items.every(i => !i.error && (!id || (i.info && inScope(i.info, id, props.projectId, true))))))
  const add = (files: File[]) => {
    if (writable && !busy && limits) drafts.add(id, files, limits, props.projectId)
  }
  async function submit(text: string) {
    if (!ready || !choice || !text.trim()) return false
    const prepared = await drafts.prepare(id, createChat && (async () => {
      const target = await createChat()
      if (target) store.moveChoice(target, choice)
      return target
    }))
    if (!prepared) return false
    const { target, ids } = prepared
    if (id) store.choose(target, choice)
    return store.send(target, { text, model: choice, file_ids: ids, skill_ids: [...(props.skillIds ?? [])] }, writable)
  }
  return { job, store, models, choice, select, busy, writable, ready, submit, id, modelReady,
    draft, settings, limits, filesError, add, currentUserId, projectId: props.projectId }
}
