import { api } from '../../../api/client'
import type { components } from '../../../api/generated/schema'

type Schemas = components['schemas']
export type Choice = Schemas['ModelChoice']
export type Send = Schemas['MessageSend']
export type RequestState = Schemas['RequestState']
export type Failure = Schemas['PublicFailure']
export type Catalog = Awaited<ReturnType<typeof chatsApi.models>>
export type Message = components['schemas']['Message']
export type Chat = components['schemas']['Chat']
export type Hit = components['schemas']['ChatSearchHit']

const params = (id: string) => ({ path: { id } })

export const chatsApi = {
  models: (signal?: AbortSignal) => api.get('/models', { signal }),
  send: (id: string, body: Send, key: string, signal?: AbortSignal) =>
    api.post('/chats/{id}/messages', { params: params(id), body, signal, headers: { 'Idempotency-Key': key } }),
  request: (id: string, signal?: AbortSignal) => api.get('/requests/{id}', { params: params(id), signal }),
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
