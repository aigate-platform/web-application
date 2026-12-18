import { expectTypeOf, test } from 'vitest'
import { api } from '../../src/api/client'
import type { components } from '../../src/api/generated/schema'

// Checked by tsc. Never execute requests in this suite.
function contract() {
  const headers = { 'Idempotency-Key': 'test' }
  const bodyForSend: components['schemas']['MessageSend'] = {
    text: 'test', model: { mode: 'manual', model_id: 'test' }, file_ids: [], skill_ids: [],
  }
  expectTypeOf(api.post('/chats/{id}/messages', { params: { path: { id: 'a' } }, headers, body: bodyForSend }))
    .resolves.toEqualTypeOf<components['schemas']['Accepted']>()
  expectTypeOf(api.get('/requests/{id}', { params: { path: { id: 'a' } } }))
    .resolves.toEqualTypeOf<components['schemas']['RequestState']>()
  expectTypeOf(api.get('/models')).resolves.toMatchTypeOf<{ auto_available: boolean, items: components['schemas']['PublicModel'][] }>()
  type Message = components['schemas']['Message']
  expectTypeOf(api.get('/chats/{id}/messages', { params: { path: { id: 'test' }, query: { cursor: 'old', limit: 20 } } }))
    .resolves.toMatchTypeOf<{ items: Message[], next_cursor?: string }>()
  // @ts-expect-error History always requires a chat ID.
  api.get('/chats/{id}/messages')
  type Chat = components['schemas']['Chat']
  const params = { path: { id: 'test' } }
  type FileInfo = components['schemas']['FileInfo']
  expectTypeOf(api.get('/settings/client')).resolves.toEqualTypeOf<components['schemas']['ClientSettings']>()
  expectTypeOf(api.post('/files', { body: { file: new Blob(), metadata: { chat_id: 'test' } } }))
    .resolves.toEqualTypeOf<FileInfo>()
  expectTypeOf(api.get('/files/{id}', { params })).resolves.toEqualTypeOf<FileInfo>()
  expectTypeOf(api.get('/files/{id}/preview', { params })).resolves.toEqualTypeOf<string>()
  // @ts-expect-error A binary upload must target an existing chat.
  api.post('/files', { body: { file: new Blob(), metadata: {} } })
  const body = { title: 'Новый чат' }
  expectTypeOf(api.get('/chats/{id}', { params })).toEqualTypeOf<Promise<Chat>>()
  expectTypeOf(api.post('/chats', { body })).toEqualTypeOf<Promise<Chat>>()
  expectTypeOf(api.patch('/chats/{id}', { params, body })).toEqualTypeOf<Promise<Chat>>()
  expectTypeOf(api.delete('/chats/{id}', { params })).toEqualTypeOf<Promise<components['schemas']['Deleted']>>()
  expectTypeOf(api.get('/auth/me')).toEqualTypeOf<Promise<components['schemas']['Session']>>()
  expectTypeOf(api.post('/skills', { body: { name: 'Навык', text: '' } })).toEqualTypeOf<Promise<components['schemas']['Skill']>>()
  expectTypeOf(api.patch('/skills/{id}', { params, body: { text: 'Инструкция' } }))
    .toEqualTypeOf<Promise<components['schemas']['Skill']>>()
  // @ts-expect-error skill input requires text
  api.post('/skills', { body: { name: 'Навык' } })
  expectTypeOf(api.post('/auth/logout')).toEqualTypeOf<Promise<void>>()
  expectTypeOf(api.get('/files/{id}/download', { params: { path: { id: 'test' } } }))
    .toEqualTypeOf<Promise<Blob>>()
  // @ts-expect-error unknown path
  api.get('/unknown')
  // @ts-expect-error wrong method
  api.get('/auth/login')
  // @ts-expect-error no body
  api.post('/auth/login')
  // @ts-expect-error incorrect DTO
  api.post('/auth/login', { body: { login: 1, password: false } })
  // @ts-expect-error path parameter required
  api.get('/chats/{id}')
  // @ts-expect-error required query q
  api.get('/chats/search', { params: { query: { limit: 1 } } })
  // @ts-expect-error unsupported query parameter
  api.get('/chats', { params: { query: { unknown: true } } })
  // @ts-expect-error CSRF is managed by the client
  api.post('/auth/logout', { headers: { 'X-CSRF-Token': 'test' } })
  // @ts-expect-error Idempotency-Key required
  api.post('/chats/{id}/messages', { params: { path: { id: 'test' } },
    body: { text: 'test', model: { mode: 'auto' }, file_ids: [], skill_ids: [] } })
  // @ts-expect-error response type cannot be supplied by caller
  api.get<number>('/auth/me')
}

test('type checks are compile-only', () => {
  expectTypeOf(contract).toBeFunction()
})
