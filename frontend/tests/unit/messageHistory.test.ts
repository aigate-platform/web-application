import { afterEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { createChatsMock } from '../../src/app/dev/chatsMock'
import { createSkillsMock } from '../../src/app/dev/skillsMock'
import { chatsApi } from '../../src/features/chats/api/chatsApi'
import { authorName, accessLost, orderedMessages, sourceHref } from '../../src/features/chats/lib/messageHistory'
import { historyKey } from '../../src/features/chats/model/chatKeys'

afterEach(() => vi.unstubAllGlobals())

function setup() {
  const mock = createChatsMock(createSkillsMock().owns)
  const transport = vi.fn((url: URL, init: RequestInit) => mock('user', url, init))
  vi.stubGlobal('location', { origin: 'https://ui.test' })
  vi.stubGlobal('fetch', transport)
  return transport
}

test('GET history follows older cursors without reversing items or mutating pages', async () => {
  const transport = setup()
  const pages = [await chatsApi.messages('user-1')]
  for (let i = 0; i < 3; i++) {
    const cursor = pages[i]!.next_cursor
    expect(cursor).toBeTruthy()
    pages.push(await chatsApi.messages('user-1', cursor))
  }
  expect(transport.mock.calls[0]![1].method).toBe('GET')
  expect(transport.mock.calls[0]![0].pathname).toBe('/api/v1/chats/user-1/messages')
  expect(transport.mock.calls[1]![0].searchParams.get('cursor')).toBe(pages[0]!.next_cursor)
  expect(pages.map(page => page.items.length)).toEqual([20, 20, 20, 5])
  expect(pages[3]!.next_cursor).toBeUndefined()
  expect(orderedMessages(pages).map(item => item.message_id)).toEqual(
    Array.from({ length: 65 }, (_, i) => 'user-1-' + i))
  expect(pages[0]!.items[0]!.message_id).toBe('user-1-45')
})

test('overlapping pages, empty pages and identical timestamps preserve server order', async () => {
  setup()
  const [a, b] = (await chatsApi.messages('user-0')).items
  const older = { ...a!, created_at: b!.created_at }
  expect(orderedMessages([{ items: [b!] }, { items: [] }, { items: [older, b!] }])).toEqual([older, b])
  expect(orderedMessages([])).toEqual([])
})

test('authors, model and synthetic search use message data', async () => {
  setup()
  const [a, b] = (await chatsApi.messages('user-0')).items
  expect(authorName(a!, 'user')).toBe('Вы')
  expect(authorName(a!, 'other')).toBe(a!.author!.display_name)
  expect(authorName({ ...a!, author: { ...a!.author!, deleted: true } }, 'other')).toBe('Удалённый пользователь')
  expect(authorName(b!, 'user')).toBe('ИИ Шлюз')
  expect(b!.model_id).toBeTruthy()
  expect((await chatsApi.search('нашей встречи')).items[0]?.message_id).toBe(a!.message_id)
  expect((await chatsApi.messages('user-3')).items[1]!.warnings.length).toBe(1)
  expect((await chatsApi.messages('user-2')).items[1]!.sources.length).toBe(2)
})

test('message cache separates accounts and chats', () => {
  expect(historyKey('u', '1')).not.toEqual(historyKey('v', '1'))
  expect(historyKey('u', '1')).not.toEqual(historyKey('u', '2'))
})

test.each([400, 401, 403, 404, 409, 422, 500, 503, 504])('history failure %i', async status => {
  setup()
  vi.stubGlobal('fetch', () => Response.json({}, { status }))
  const error = await chatsApi.messages('user-1').catch(e => e)
  expect(error).toBeInstanceOf(ApiError)
  expect(accessLost(error)).toBe([401, 403, 404].includes(status))
})

test.each(['//other.site', 'https://other.site', 'javascript:alert(1)', 'data:text/html,test',
  '/\\other.site', '/internal', '/a/../internal/path', '/%69nternal/x', '/%2fother', '/%zz',
  '/%5cevil', '/%252Finternal'])('reject unsafe source %s', href => {
  expect(sourceHref(href)).toBeUndefined()
})

test('preserve relative source address', () => {
  expect(sourceHref('/files?id=x#page')).toBe('/files?id=x#page')
})
