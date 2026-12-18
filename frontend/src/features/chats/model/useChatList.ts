import { useInfiniteQuery } from '@tanstack/react-query'
import { chatsApi, type Chat, type Hit } from '../api/chatsApi'
import { lists } from './chatKeys'

export function personalRows(items: (Chat | Hit)[]) {
  return items.filter(item => item.project_id === null)
}

export function useChatList(user: string, q: string) {
  const result = useInfiniteQuery({
    queryKey: [...lists(user), q],
    initialPageParam: undefined as string | undefined,
    queryFn: async ({ pageParam, signal }) => {
      const page = q ? await chatsApi.search(q, pageParam, signal) : await chatsApi.list(pageParam, signal)
      return { items: personalRows(page.items), next: page.next_cursor }
    },
    getNextPageParam: page => page.next,
    retry: false,
  })
  return { ...result, rows: result.data?.pages.flatMap(page => page.items) ?? [] }
}

// FR-CHAT-003: personal list/search results belong to the current account.
// can_write governs composing messages, not the owner's management actions.
export function personalChatActions(item: Chat | Hit) {
  return item.project_id === null ? ['rename', 'remove'] as const : [] as const
}
