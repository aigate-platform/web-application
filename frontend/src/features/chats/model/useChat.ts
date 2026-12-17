import { useQuery } from '@tanstack/react-query'
import { ApiError } from '../../../api/errors'
import { chatsApi } from '../api/chatsApi'
import { detail } from './chatKeys'

export function useChat(user: string, id?: string) {
  return useQuery({
    queryKey: detail(user, id),
    enabled: !!id,
    retry: false,
    refetchOnMount: 'always',
    queryFn: async ({ signal }) => {
      if (!id) throw new Error('Чат не выбран')
      const chat = await chatsApi.get(id, signal)
      if (chat.project_id !== null || chat.chat_id !== id) throw new ApiError('http', 404)
      return chat
    },
  })
}
