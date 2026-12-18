import { useInfiniteQuery } from '@tanstack/react-query'
import { needsRefresh } from '../../files/lib/files'
import { nextFileCursor } from '../../files/model/filePages'
import { knowledgeApi } from '../api/knowledgeApi'

export const knowledgeKey = (user: string) => ['knowledge', user] as const
export const knowledgeListKey = (user: string) => [...knowledgeKey(user), 'list'] as const

export function useKnowledge(user: string, admin: boolean) {
  return useInfiniteQuery({
    queryKey: knowledgeListKey(user),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => knowledgeApi.list(pageParam, signal),
    getNextPageParam: nextFileCursor,
    retry: false,
    refetchInterval: query => admin && !query.state.error &&
      query.state.data?.pages.some(page => page.items.some(file => needsRefresh(file, true))) ? 2000 : false,
  })
}
