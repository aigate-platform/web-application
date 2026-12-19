import { skipToken, useQuery } from '@tanstack/react-query'
import { getChatOwner } from '../api/adminChatsApi'

export function useAdminChatOwner(user: string, id?: string) {
  const query = useQuery({
    queryKey: ['adminChatOwner', user, id],
    queryFn: id ? ({ signal }) => getChatOwner(id, signal) : skipToken,
    gcTime: 0,
  })
  return query.isSuccess && query.data.user_id === id ? query.data.display_name.trim() : undefined
}
