import { api } from '../../../api/client'
import { FILE_PAGE_SIZE } from '../../files/model/filePages'

const params = (id: string) => ({ path: { id } })

export const knowledgeApi = {
  list: (cursor?: string, signal?: AbortSignal) =>
    api.get('/knowledge', { params: { query: { cursor, limit: FILE_PAGE_SIZE } }, signal }),
  info: (id: string, signal?: AbortSignal) =>
    api.get('/knowledge/{id}', { params: params(id), signal }),
  download: (id: string, signal?: AbortSignal) =>
    api.get('/knowledge/{id}/download', { params: params(id), signal }),
  upload: (file: File) => api.post('/admin/knowledge', { body: { file } }),
  remove: (id: string) => api.delete('/admin/knowledge/{id}', { params: params(id) }),
}
