export const modelsKey = (user: string) => ['models', user] as const
export const requestKey = (user: string, chat: string, request?: string) =>
  ['chats', user, 'request', chat, ...(request ? [request] : [])] as const
export const historyKey = (user: string, id?: string) => ['chats', user, 'messages', id] as const
export const lists = (user: string) => ['chats', user, 'lists'] as const
export const detail = (user: string, id?: string) => ['chats', user, 'detail', id] as const
export const chatPath = (id: string) => '/chats/' + encodeURIComponent(id)
export function validTitle(value: string) {
  return !!value.trim() && Array.from(value.trim()).length <= 256
}
