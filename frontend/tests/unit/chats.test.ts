import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { createMock } from '../../src/app/dev/authMock'
import { setCsrfToken, clearCsrfToken } from '../../src/api/csrf'
import { chatsApi } from '../../src/features/chats/api/chatsApi'
import { personalRows, personalChatActions } from '../../src/features/chats/model/useChatList'
import { chatPath, detail, validTitle } from '../../src/features/chats/model/chatKeys'
import { formatChatDate } from '../../src/features/chats/lib/formatChatDate'
import { activeCabinet, isChatPath } from '../../src/app/router/navigation'

let mock: ReturnType<typeof createMock>
async function login(login: string) {
  const response = await mock(new URL('https://ui.test/api/v1/auth/login'), {
    method: 'POST', body: JSON.stringify({ login, password: 'Demo-Access-2026' }),
  })
  setCsrfToken((await response.json()).csrf_token)
}

beforeEach(async () => {
  mock = createMock()
  vi.stubGlobal('fetch', mock)
  vi.stubGlobal('location', { origin: 'https://ui.test' })
  await login('demo_user')
})
afterEach(() => {
  clearCsrfToken()
  vi.unstubAllGlobals()
})

test('history follows the chat lifetime and user permissions', async () => {
  const { chat_id } = await chatsApi.create()
  expect(await chatsApi.messages(chat_id)).toEqual({ items: [] })
  await login('demo_mod')
  await expect(chatsApi.messages(chat_id)).rejects.toMatchObject({ status: 404 })
  await login('demo_user')
  await chatsApi.remove(chat_id)
  await expect(chatsApi.messages(chat_id)).rejects.toMatchObject({ status: 404 })
  expect((await chatsApi.get('demo_user-6')).can_write).toBe(false)
  expect((await chatsApi.messages('demo_user-6')).items.length).toBeGreaterThan(0)
})

test('personal CRUD, title and message hits, soft delete', async () => {
  const chat = await chatsApi.create()
  expect(chat).toMatchObject({ title: 'Новый чат', project_id: null })
  const id = chat.chat_id
  expect(await chatsApi.get(id)).toEqual(chat)
  await chatsApi.rename(id, 'Календарь')
  expect((await chatsApi.search('календарь')).items[0]?.chat_id).toBe(id)
  expect((await chatsApi.search('встречи')).items.some(hit => hit.message_id)).toBe(true)
  expect((await chatsApi.remove(id)).id).toBe(id)
  expect((await chatsApi.search('календарь')).items).toEqual([])
  expect((await chatsApi.list()).items.some(item => item.chat_id === id)).toBe(false)
  await expect(chatsApi.get(id)).rejects.toMatchObject({ status: 404 })
})

test('server order and cursor survive a page without personal hits', async () => {
  const first = await chatsApi.search('проектная заметка')
  expect(personalRows(first.items)).toEqual([])
  expect(first.next_cursor).toBeTruthy()
  const last = await chatsApi.search('проектная заметка', first.next_cursor)
  expect(personalRows(last.items).map(hit => hit.chat_id)).toEqual(['demo_user-2'])
  expect(last.next_cursor).toBeUndefined()
  const list = await chatsApi.list()
  expect(list.items).toHaveLength(20)
  const second = await chatsApi.list(list.next_cursor)
  expect(second.items[0]?.chat_id).toBe('demo_user-20')
  expect((await chatsApi.list(second.next_cursor)).next_cursor).toBeUndefined()
})

test('user boundaries and CSRF', async () => {
  const { chat_id } = await chatsApi.create()
  await login('demo_mod')
  expect(detail('demo_mod', chat_id)).not.toEqual(detail('demo_user', chat_id))
  await expect(chatsApi.get(chat_id)).rejects.toMatchObject({ status: 404 })
  await expect(chatsApi.remove(chat_id)).rejects.toMatchObject({ status: 404 })
  setCsrfToken('wrong')
  await expect(chatsApi.create()).rejects.toMatchObject({ status: 403 })
})

test('title constraints and dates', () => {
  expect(validTitle('   ')).toBe(false)
  expect(validTitle('я'.repeat(256))).toBe(true)
  expect(validTitle('я'.repeat(257))).toBe(false)
  const now = new Date(2026, 0, 1)
  expect(formatChatDate(now.toISOString(), now)).toContain('Сегодня')
  expect(formatChatDate(new Date(2025, 11, 31).toISOString(), now)).toContain('Вчера')
  expect(formatChatDate(new Date(2025, 11, 30).toISOString(), now)).toContain('2025')
})

test('direct links stay in the workspace', () => {
  for (const role of ['user', 'administrator', 'moderator'] as const)
    expect(activeCabinet(role, chatPath('abc'))?.home).toBe('/chats')
  for (const path of ['/chats/a/b', '//host', '/chats/..', '/chats/%2e.', '/chats/a?b'])
    expect(isChatPath(path)).toBe(false)
})

test.each([400, 403, 404, 409, 422, 500, 503, 504])('reports HTTP %i', async status => {
  vi.stubGlobal('fetch', async () => Response.json({}, { status }))
  await expect(chatsApi.get('abc')).rejects.toMatchObject({ status })
})

test('owners can manage personal chats without message write access, including search results', async () => {
  const chat = await chatsApi.get('demo_user-6')
  expect(chat.can_write).toBe(false)
  expect(personalChatActions(chat)).toEqual(['rename', 'remove'])
  const hit = (await chatsApi.search(chat.title)).items.find(item => item.chat_id === chat.chat_id)!
  expect(personalChatActions(hit)).toEqual(['rename', 'remove'])
  expect(personalChatActions({ ...chat, project_id: 'p', can_write: true })).toEqual([])
  await expect(chatsApi.send(chat.chat_id, {
    text: 'test', model: { mode: 'auto' }, file_ids: [], skill_ids: [],
  }, 'key')).rejects.toMatchObject({ status: 403 })
  expect((await chatsApi.rename(chat.chat_id, 'Updated')).title).toBe('Updated')
  await chatsApi.remove(chat.chat_id)
  await expect(chatsApi.get(chat.chat_id)).rejects.toMatchObject({ status: 404 })
})

test('personal chat management cannot target a different account', async () => {
  const { chat_id } = await chatsApi.create()
  await login('demo_mod')
  await expect(chatsApi.rename(chat_id, 'Another')).rejects.toMatchObject({ status: 404 })
  await expect(chatsApi.remove(chat_id)).rejects.toMatchObject({ status: 404 })
})
