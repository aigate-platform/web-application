import { useInfiniteQuery, type QueryKey } from '@tanstack/react-query'
import { useMemo } from 'react'
import { ApiError } from '../../../api/errors'
import type { Message } from '../api/chatsApi'
import { orderedMessages } from '../lib/messageHistory'

export function useServiceChatHistory(queryKey: QueryKey, chatId: string | undefined,
  load: (cursor: string | undefined, signal: AbortSignal) => Promise<{ items: Message[], next_cursor?: string }>) {
  const history = useInfiniteQuery({
    queryKey,
    queryFn: async ({ pageParam, signal }) => {
      const page = await load(pageParam, signal)
      if (page.items.some(item => item.chat_id !== chatId)) throw new ApiError('invalid-response')
      return page
    },
    enabled: !!chatId,
    initialPageParam: undefined as string | undefined,
    getNextPageParam: (last, _pages, _cursor, visited) =>
      last.next_cursor && !visited.includes(last.next_cursor) ? last.next_cursor : undefined,
    gcTime: 0,
  })
  const messages = useMemo(() => orderedMessages(history.data?.pages ?? [])
    .sort((left, right) => Date.parse(left.created_at) - Date.parse(right.created_at)), [history.data])
  const loadOlder = () => { void history.fetchNextPage({ cancelRefetch: false }) }
  const retryHistory = () => {
    if (history.isFetchNextPageError) loadOlder()
    else void history.refetch()
  }
  return { history, messages, loadOlder, retryHistory }
}
