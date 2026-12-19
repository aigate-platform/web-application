import { useQuery } from '@tanstack/react-query'
import { useEffect } from 'react'
import { useServiceChatHistory } from '../../chats/model/useServiceChatHistory'
import { getIncident, getIncidentChat, getIncidentMessages } from '../api/incidentsApi'

export function useIncidentChat(user: string, id: string) {
  const detail = useQuery({ queryKey: ['incident', user, id], queryFn: ({ signal }) => getIncident(id, signal), gcTime: 0 })
  const chat = useQuery({
    queryKey: ['incidentChat', user, id],
    queryFn: ({ signal }) => getIncidentChat(id, signal),
    gcTime: 0,
  })
  const service = useServiceChatHistory(['incidentMessages', user, id],
    chat.isSuccess && detail.isSuccess && detail.data.chat_available ? chat.data.chat_id : undefined,
    (cursor, signal) => getIncidentMessages(id, cursor, signal))
  const { history, messages } = service
  const original = detail.data?.original_message
  const highlightId = chat.data?.chat_id === original?.chat_id ? original?.message_id : undefined
  const seeking = !!highlightId && !messages.some(item => item.message_id === highlightId) && !!history.hasNextPage
  const { fetchNextPage } = history
  const loadNext = seeking && history.isSuccess && !history.isFetching && chat.isSuccess && detail.isSuccess
  useEffect(() => {
    if (loadNext) void fetchNextPage({ cancelRefetch: false })
  }, [loadNext, fetchNextPage, history.data])
  return { ...service, detail, chat, highlightId, seeking }
}
