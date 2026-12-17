import { useInfiniteQuery } from '@tanstack/react-query'
import { ApiError } from '../../../api/errors'
import { chatsApi } from '../api/chatsApi'
import { historyKey } from './chatKeys'

export function useChatMessages(user: string, id?: string) {
  return useInfiniteQuery({
    queryKey: historyKey(user, id),
    enabled: !!id,
    initialPageParam: undefined as string | undefined,
    queryFn: async ({ pageParam, signal }) => {
      if (!id) throw new ApiError('invalid-request')
      const page = await chatsApi.messages(id, pageParam, signal)
      if (page.items.some(item => item.chat_id !== id)) throw new ApiError('invalid-response')
      return page
    },
    getNextPageParam: page => page.next_cursor,
    retry: false,
    gcTime: 0,
    refetchOnMount: 'always',
  })
}
