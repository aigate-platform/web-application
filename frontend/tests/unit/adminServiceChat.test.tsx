import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { createMock } from '../../src/app/dev/authMock'
import { getAdminChat, getAdminMessages } from '../../src/features/adminChats/api/adminChatsApi'
import { AdminServiceChatPage } from '../../src/features/adminChats/components/AdminServiceChatPage'

const { useQuery, useInfiniteQuery } = vi.hoisted(() => ({ useQuery: vi.fn(), useInfiniteQuery: vi.fn() }))
vi.mock('@tanstack/react-query', () => ({ useQuery, useInfiniteQuery, skipToken: Symbol('skipToken') }))

const origin = 'https://ui.test'
let transport: ReturnType<typeof createMock>

beforeEach(() => {
  transport = createMock()
  vi.stubGlobal('location', { origin })
  vi.stubGlobal('fetch', transport)
  useQuery.mockReset()
  useInfiniteQuery.mockReset()
})
afterEach(() => vi.unstubAllGlobals())

async function login(account: string) {
  const result = await transport(new URL('/api/v1/auth/login', origin), {
    method: 'POST', body: JSON.stringify({ login: account, password: 'Demo-Access-2026' }),
  })
  expect(result.status).toBe(200)
}

function renderChat(id: string) {
  return renderToStaticMarkup(<MemoryRouter><AdminServiceChatPage user="demo_admin" id={id} /></MemoryRouter>)
}

test('reads chat metadata and the complete cursor history for an administrator', async () => {
  await login('demo_admin')
  const id = 'demo-admin-chat-3'
  await expect(getAdminChat(id)).resolves.toMatchObject({
    chat_id: id, project_id: 'demo-project-1', deleted_at: '2026-12-19T15:00:00Z',
  })
  const first = await getAdminMessages(id)
  const second = await getAdminMessages(id, first.next_cursor)
  const last = await getAdminMessages(id, second.next_cursor)
  expect([first.items.length, second.items.length, last.items.length]).toEqual([20, 20, 4])
  expect(last.next_cursor).toBeUndefined()
  const items = [...last.items, ...second.items, ...first.items]
  expect(new Set(items.map(message => message.message_id)).size).toBe(44)
  expect(items.every(message => message.chat_id === id)).toBe(true)
})

test.each(['demo_mod', 'demo_user'])('denies both service operations to %s', async account => {
  await login(account)
  await expect(getAdminChat('demo-admin-chat-1')).rejects.toMatchObject({ status: 403 })
  await expect(getAdminMessages('demo-admin-chat-1')).rejects.toMatchObject({ status: 403 })
})

test('distinguishes empty chat history from an expired or missing chat', async () => {
  await login('demo_admin')
  await expect(getAdminMessages('demo-admin-chat-26')).resolves.toEqual({ items: [] })
  await expect(getAdminChat('demo-admin-chat-expired')).rejects.toMatchObject({ status: 410 })
  await expect(getAdminMessages('demo-admin-chat-expired')).rejects.toMatchObject({ status: 410 })
  await expect(getAdminChat('missing')).rejects.toMatchObject({ status: 404 })
})

test('shows metadata, UTC deletion details and read-only history without an incident marker', async () => {
  await login('demo_admin')
  const id = 'demo-admin-chat-3'
  const chat = await getAdminChat(id)
  const first = await getAdminMessages(id)
  useQuery.mockReturnValueOnce({ isSuccess: true, data: chat })
    .mockReturnValueOnce({ isSuccess: true, data: { user_id: chat.owner_id, display_name: 'Ирина Волкова' } })
  useInfiniteQuery.mockReturnValue({ data: { pages: [first] }, hasNextPage: true })
  const html = renderChat(id)
  expect(html).toContain('href="/admin/chats"')
  expect(html).toContain(`href="/admin/chats/${id}/files"`)
  expect(html).toContain('Связанные файлы')
  const contextHref = `href="/admin/chats/${id}/requests/${id}-request-21/context"`
  expect(html.split(contextHref)).toHaveLength(2)
  expect(html.match(/>Обработанный контекст<\/a>/g)).toHaveLength(10)
  expect(html).toContain(' Только чтение</span>')
  expect(html).toContain('<dt>Владелец</dt><dd>Ирина Волкова</dd>')
  expect(html).toContain('<dt>Проект</dt><dd>Исследовательский проект</dd>')
  expect(html).toContain('<dt>Состояние</dt><dd>Удалён</dd>')
  expect(html).toContain('19.12.2026 15:00:00 UTC')
  expect(html).toContain('18.01.2027 15:00:00 UTC')
  expect(html).toContain('demo_admin')
  expect(html).toContain('Загрузить предыдущие сообщения')
  expect(html).toContain('<strong>Ответ')
  expect(html).not.toContain('Сообщение связано с инцидентом')
  expect(html).not.toContain('textarea')
})

test('uses the owner ID and dash for a personal chat without a directory name or history', async () => {
  await login('demo_admin')
  const chat = await getAdminChat('demo-admin-chat-4')
  useQuery.mockReturnValueOnce({ isSuccess: true, data: chat }).mockReturnValueOnce({ isError: true })
  useInfiniteQuery.mockReturnValue({ data: { pages: [{ items: [] }] } })
  const html = renderChat(chat.chat_id)
  expect(html).toContain('<dt>Владелец</dt><dd>demo_unknown</dd>')
  expect(html).toContain('<dt>Проект</dt><dd>—</dd>')
  expect(html).toContain('В чате нет сообщений')
  expect(html).not.toContain('Чат удалён')
})

test('shows the project ID when the service chat has no project name', async () => {
  await login('demo_admin')
  const chat = await getAdminChat('demo-admin-chat-2')
  useQuery.mockReturnValueOnce({ isSuccess: true, data: chat }).mockReturnValueOnce({ isError: true })
  useInfiniteQuery.mockReturnValue({ data: { pages: [{ items: [] }] } })
  expect(renderChat(chat.chat_id)).toContain('<dt>Проект</dt><dd>demo-project-2</dd>')
})

test.each([403, 404, 410])('hides previously loaded messages on HTTP %s', async status => {
  await login('demo_admin')
  const id = 'demo-admin-chat-1'
  const chat = await getAdminChat(id)
  const first = await getAdminMessages(id)
  useQuery.mockReturnValueOnce({ isSuccess: true, data: chat }).mockReturnValueOnce({})
  useInfiniteQuery.mockReturnValue({
    isError: true, error: new ApiError('http', status), data: { pages: [first] },
  })
  const html = renderChat(id)
  expect(html).toContain(status === 410 ? 'Срок доступа к чату истёк' : 'Чат недоступен')
  expect(html).not.toContain('История сообщений')
  expect(html).not.toContain(chat.title)
})
