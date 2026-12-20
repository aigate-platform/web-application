import { api } from '../../../api/client'
import { ApiError, isRecord } from '../../../api/errors'
import type { components, operations } from '../../../api/generated/schema'

export type AdminChat = components['schemas']['ServiceChat']
type AdminChatQuery = NonNullable<operations['listAdminChats']['parameters']['query']>
export type AdminChatFilters = Pick<AdminChatQuery, 'q' | 'user_id' | 'project_id' | 'deleted'>

export function listAdminChats(filters: AdminChatFilters, cursor?: string, signal?: AbortSignal) {
  const q = filters.q?.trim() || undefined
  const project_id = filters.project_id?.trim() || undefined
  return api.get('/admin/chats', { params: { query: { ...filters, q, project_id, cursor, limit: 10 } }, signal })
}

export async function listAdminChatFilterOptions(signal?: AbortSignal) {
  const options = await api.get('/admin/chats/filter-options', { signal })
  if (!Array.isArray(options.projects) || !options.projects.every(item => isRecord(item) &&
      typeof item.project_id === 'string' && (item.project_name === null || typeof item.project_name === 'string'))) {
    throw new ApiError('invalid-response', 200)
  }
  return options
}

export function getAdminChat(id: string, signal?: AbortSignal) {
  return api.get('/admin/chats/{id}', { params: { path: { id } }, signal })
}

export function getAdminMessages(id: string, cursor?: string, signal?: AbortSignal) {
  return api.get('/admin/chats/{id}/messages', { params: { path: { id }, query: { cursor, limit: 20 } }, signal })
}

export function getAdminChatFiles(id: string, cursor?: string, signal?: AbortSignal) {
  return api.get('/admin/chats/{id}/files', { params: { path: { id }, query: { cursor, limit: 10 } }, signal })
}

export function getAdminRequestContext(id: string, cursor?: string, signal?: AbortSignal) {
  return api.get('/admin/requests/{id}/context', { params: { path: { id }, query: { cursor, limit: 20 } }, signal })
}

export function downloadAdminFile(id: string, signal?: AbortSignal) {
  return api.get('/admin/files/{id}/download', { params: { path: { id } }, signal })
}

export function previewAdminFile(id: string, signal?: AbortSignal) {
  return api.get('/admin/files/{id}/preview', { params: { path: { id } }, signal })
}

export function listChatOwners(q: string, cursor?: string, signal?: AbortSignal) {
  return api.get('/admin/users', { params: { query: { q: q.trim() || undefined, cursor, limit: 20 } }, signal })
}

export function getChatOwner(id: string, signal?: AbortSignal) {
  return api.get('/admin/users/{id}', { params: { path: { id } }, signal })
}
