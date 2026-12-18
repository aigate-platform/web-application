import { api } from '../../../api/client'
import type { components } from '../../../api/generated/schema'
import { FILE_PAGE_SIZE } from '../model/filePages'

export type FileInfo = components['schemas']['FileInfo']
export type Settings = components['schemas']['ClientSettings']
export type Project = components['schemas']['Project']
export type ScopeFilter = { chat_id: string, project_id?: never } | { project_id: string, chat_id?: never }
const path = (id: string) => ({ path: { id } })
export const filesApi = {
  settings: (signal?: AbortSignal) => api.get('/settings/client', { signal }),
  upload: (chat_id: string, file: File, signal?: AbortSignal) =>
    api.post('/files', { body: { file, metadata: { chat_id } }, signal }),
  projects: (cursor?: string, signal?: AbortSignal) =>
    api.get('/projects', { params: { query: { cursor } }, signal }),
  remove: (id: string) => api.delete('/files/{id}', { params: path(id) }),
  list: (scope?: ScopeFilter, cursor?: string, signal?: AbortSignal) =>
    api.get('/files', { params: { query: { ...scope, cursor, limit: FILE_PAGE_SIZE } }, signal }),
  info: (id: string, signal?: AbortSignal) => api.get('/files/{id}', { params: path(id), signal }),
  preview: (id: string, signal?: AbortSignal) => api.get('/files/{id}/preview', { params: path(id), signal }),
  download: (id: string, signal?: AbortSignal) => api.get('/files/{id}/download', { params: path(id), signal }),
}

export const fileKey = (user: string, chat: string, id?: string) =>
  ['files', user, chat, ...(id ? [id] : [])] as const
