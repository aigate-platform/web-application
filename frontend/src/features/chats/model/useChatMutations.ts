import { useMutation, useQueryClient } from '@tanstack/react-query'
import { chatsApi, type Chat } from '../api/chatsApi'
import { detail, lists } from './chatKeys'

export function useChatMutations(user: string) {
  const client = useQueryClient()
  const refresh = () => client.invalidateQueries({ queryKey: lists(user) })
  async function update(chat: Chat) {
    const queryKey = detail(user, chat.chat_id)
    await client.cancelQueries({ queryKey })
    client.setQueryData(queryKey, chat)
    void refresh()
  }
  const create = useMutation({ mutationFn: chatsApi.create, onSuccess: update })
  const rename = useMutation({
    mutationFn: ({ id, title }: { id: string, title: string }) => chatsApi.rename(id, title),
    onSuccess: update,
  })
  const remove = useMutation({
    mutationFn: chatsApi.remove,
    onSuccess: (_, id) => {
      client.removeQueries({ queryKey: detail(user, id) })
      void refresh()
    },
  })
  return { create, rename, remove }
}
