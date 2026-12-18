import { infiniteQueryOptions, useInfiniteQuery, type InfiniteData } from '@tanstack/react-query'
import { ApiError } from '../../../api/errors'
import { chatsApi, type Message, type RequestState } from '../api/chatsApi'
import { includePrompt, orderedMessages } from '../lib/messageHistory'
import { historyKey } from './chatKeys'

type History = InfiniteData<Awaited<ReturnType<typeof chatsApi.messages>>>

// A refetch reads the same number of pages, but the newest page slides on
// every append. Keep displaced rows and answers not yet visible to listMessages.
function retainHistory(previous: History | undefined, fresh: History): History {
  if (!previous?.pages.length || !fresh.pages.length) return fresh
  const received = new Set(fresh.pages.flatMap(page => page.items.map(item => item.message_id)))
  const after = new Map<string | undefined, Message[]>()
  let anchor: string | undefined
  for (const row of orderedMessages(previous.pages)) {
    if (received.has(row.message_id)) {
      anchor = row.message_id
    } else {
      const group = after.get(anchor) ?? []
      group.push(row)
      after.set(anchor, group)
    }
  }
  if (!after.size) return fresh
  const pages = fresh.pages.map((page, index) => {
    const items = index === fresh.pages.length - 1 ? [...(after.get(undefined) ?? [])] : []
    for (const row of page.items) {
      items.push(row, ...(after.get(row.message_id) ?? []))
    }
    return { ...page, items }
  })
  return { ...fresh, pages }
}

export function completedAnswer(result: RequestState) {
  const answer = result.answer
  if (result.status !== 'completed' || !answer ||
      answer.chat_id !== result.chat_id || answer.request_id !== result.request_id) return
  const warnings = [...answer.warnings]
  for (const warning of result.warnings) {
    if (!warnings.some(w => w.code === warning.code && w.message === warning.message)) warnings.push(warning)
  }
  return { ...answer, model_id: answer.model_id ?? result.model_id, warnings }
}

export function withPrompt(history: History | undefined, prompt: Message) {
  const page = history?.pages[0]
  if (!page || orderedMessages(history.pages).some(row => row.message_id === prompt.message_id)) return history
  const items = includePrompt(page.items, prompt)
  return { ...history, pages: [{ ...page, items }, ...history.pages.slice(1)] }
}

// Commit the completed answer before another POST can replace the active job.
export function withAnswer(history: History | undefined, result: RequestState) {
  const final = completedAnswer(result)
  if (!history?.pages.length || !final) return history
  const pages = [...history.pages]
  const page = pages[0]!
  const items = page.items.filter(row => row.message_id !== final.message_id)
  const prompt = items.findIndex(row => row.message_id === result.message_id)
  items.splice(prompt < 0 ? items.length : prompt + 1, 0, final)
  pages[0] = { ...page, items }
  return { ...history, pages }
}

export function messageOptions(user: string, id?: string) {
  return infiniteQueryOptions({
    queryKey: historyKey(user, id),
    enabled: !!id,
    initialPageParam: undefined as string | undefined,
    queryFn: async ({ pageParam, signal }) => {
      if (!id) throw new ApiError('invalid-request')
      const page = await chatsApi.messages(id, pageParam, signal)
      if (page.items.some(item => item.chat_id !== id)) throw new ApiError('invalid-response')
      return page
    },
    structuralSharing: (old, next) => retainHistory(old as History | undefined, next as History),
    getNextPageParam: page => page.next_cursor,
    retry: false,
    gcTime: 0,
    refetchOnMount: 'always',
  })
}

export function useChatMessages(user: string, id?: string) {
  return useInfiniteQuery(messageOptions(user, id))
}
