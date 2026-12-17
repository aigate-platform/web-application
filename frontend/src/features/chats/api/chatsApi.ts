import { api } from '../../../api/client'
import type { components } from '../../../api/generated/schema'

export type Message = components['schemas']['Message']
export type Chat = components['schemas']['Chat']
export type Hit = components['schemas']['ChatSearchHit']

const params = (id: string) => ({ path: { id } })

export const chatsApi = {
  messages: (id: string, cursor?: string, signal?: AbortSignal) =>
    api.get('/chats/{id}/messages', { params: { path: { id }, query: { cursor, limit: 20 } }, signal }),
  list: (cursor?: string, signal?: AbortSignal) =>
    api.get('/chats', { params: { query: { cursor, limit: 20 } }, signal }),
  search: (q: string, cursor?: string, signal?: AbortSignal) =>
    api.get('/chats/search', { params: { query: { q, cursor, limit: 20 } }, signal }),
  get: (id: string, signal?: AbortSignal) =>
    api.get('/chats/{id}', { params: params(id), signal }),
  create: () => api.post('/chats', { body: { title: 'Новый чат' } }),
  rename: (id: string, title: string) =>
    api.patch('/chats/{id}', { params: params(id), body: { title } }),
  remove: (id: string) => api.delete('/chats/{id}', { params: params(id) }),
}
