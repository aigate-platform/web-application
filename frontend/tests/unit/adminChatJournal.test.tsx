import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { createMock } from '../../src/app/dev/authMock'
import { activeCabinet } from '../../src/app/router/navigation'
import { getChatOwner, listAdminChats, listChatOwners } from '../../src/features/adminChats/api/adminChatsApi'
import { AdminChatJournal } from '../../src/features/adminChats/components/AdminChatJournal'

const { useQuery, useInfiniteQuery } = vi.hoisted(() => ({ useQuery: vi.fn(), useInfiniteQuery: vi.fn() }))
vi.mock('@tanstack/react-query', () => ({ useQuery, useInfiniteQuery }))

const origin = 'https://ui.test'
let transport: ReturnType<typeof createMock>

beforeEach(() => {
  transport = createMock()
  vi.stubGlobal('location', { origin })
  vi.stubGlobal('fetch', transport)
  useQuery.mockReset()
  useInfiniteQuery.mockReturnValue({})
})
afterEach(() => vi.unstubAllGlobals())

async function login(account: string) {
  const result = await transport(new URL('/api/v1/auth/login', origin), {
    method: 'POST', body: JSON.stringify({ login: account, password: 'Demo-Access-2026' }),
  })
  expect(result.status).toBe(200)
}

function renderJournal() {
  return renderToStaticMarkup(<MemoryRouter><AdminChatJournal user="demo_admin" /></MemoryRouter>)
}

test('paginates via the server and combines search and filters', async () => {
  await login('demo_admin')
  const filter = { q: ' Демонстрационная переписка ' }
  const first = await listAdminChats(filter)
  const second = await listAdminChats(filter, first.next_cursor)
  const last = await listAdminChats(filter, second.next_cursor)
  expect([first.items.length, second.items.length, last.items.length]).toEqual([10, 10, 6])
  expect(last.next_cursor).toBeUndefined()
  expect(new Set([...first.items, ...second.items, ...last.items].map(chat => chat.chat_id)).size).toBe(26)
  const filtered = await listAdminChats({ q: 'переписка 3', user_id: 'demo_former', project_id: ' demo-project-1 ', deleted: true })
  expect(filtered.items.map(chat => chat.chat_id)).toEqual(['demo-admin-chat-3'])
  const active = await listAdminChats({ deleted: false })
  expect(active.items.length).toBeGreaterThan(0)
  expect(active.items.every(chat => chat.deleted_at === null)).toBe(true)
})

test('resolves known owners including deleted accounts through the administrative directory', async () => {
  await login('demo_admin')
  await expect(getChatOwner('demo_former')).resolves.toMatchObject({ status: 'deleted', display_name: 'Ирина Волкова' })
  await expect(getChatOwner('demo_unknown')).rejects.toMatchObject({ status: 404 })
  const { items } = await listChatOwners('Ирина')
  expect(items.map(account => account.user_id)).toEqual(['demo_former'])
})

test.each([['demo_mod', 'moderator'], ['demo_user', 'user']] as const)('rejects non-administrator %s', async (account, role) => {
  await login(account)
  await expect(listAdminChats({})).rejects.toMatchObject({ status: 403 })
  await expect(listChatOwners('')).rejects.toMatchObject({ status: 403 })
  await expect(getChatOwner('demo_user')).rejects.toMatchObject({ status: 403 })
  expect(activeCabinet(role, '/admin/chats')).toBeUndefined()
  expect(activeCabinet(role, '/admin/chats/demo-admin-chat-1')).toBeUndefined()
  expect(activeCabinet('administrator', '/admin/chats/demo-admin-chat-1')).toBeTruthy()
})

test('renders project IDs, deletion states, owner labels and links to the reserved chat route', async () => {
  await login('demo_admin')
  const data = await listAdminChats({})
  const owner = await getChatOwner('demo_former')
  useQuery.mockImplementation(({ queryKey }) => queryKey[0] === 'adminChats' ? { data } :
    queryKey[2] === owner.user_id ? { isSuccess: true, data: owner } : { isError: true })
  const html = renderJournal()
  expect(html).toContain('href="/admin/chats/demo-admin-chat-1"')
  expect(html).toContain('Ирина Волкова')
  expect(html).toContain('demo_unknown')
  expect(html).toMatch(/<span[^>]*class="[^"]*muted[^"]*">—<\/span>/)
  expect(html).not.toContain('Личный чат')
  expect(html).toContain('demo-project-1')
  expect(html).toContain('Не удалён')
  expect(html).toMatch(/<span[^>]*class="[^"]*deleted[^"]*">Удалён<\/span>/)
  expect(html).toContain('Страницы журнала чатов')
})

test('hides filters, cached rows and pagination on failure', async () => {
  await login('demo_admin')
  const data = await listAdminChats({})
  useQuery.mockReturnValue({ isError: true, data, error: new ApiError('http', 500) })
  const html = renderJournal()
  expect(html).toContain('Не удалось загрузить журнал чатов')
  expect(html).not.toContain('Поиск чатов')
  expect(html).not.toContain('<table')
  expect(html).not.toContain('Страницы журнала чатов')
  expect(html).not.toContain('Сбросить')
})

test('keeps filters visible on a successful empty result', () => {
  useQuery.mockReturnValue({ data: { items: [] } })
  const html = renderJournal()
  expect(html).toContain('Чаты не найдены')
  expect(html).toContain('Поиск чатов')
  expect(html).toContain('ID проекта')
  expect(html).toMatch(/<button[^>]*disabled[^>]*><span>Сбросить<\/span><\/button>/)
})
