import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { createMock } from '../../src/app/dev/authMock'
import { activeCabinet } from '../../src/app/router/navigation'
import { getChatOwner, listAdminChatFilterOptions, listAdminChats, listChatOwners, type AdminChatFilters } from '../../src/features/adminChats/api/adminChatsApi'
import { AdminChatJournal } from '../../src/features/adminChats/components/AdminChatJournal'
import { cursorFilters } from '../../src/shared/lib/cursorFilters'

const { useQuery, projectQuery, useInfiniteQuery } = vi.hoisted(() => ({
  useQuery: vi.fn(), projectQuery: vi.fn(), useInfiniteQuery: vi.fn(),
}))
vi.mock('@tanstack/react-query', () => ({
  useQuery: (options: { queryKey: string[] }) => options.queryKey[0] === 'adminChatFilterOptions'
    ? projectQuery(options) : useQuery(options),
  useInfiniteQuery,
}))

const origin = 'https://ui.test'
let transport: ReturnType<typeof createMock>

beforeEach(() => {
  transport = createMock()
  vi.stubGlobal('location', { origin })
  vi.stubGlobal('fetch', transport)
  useQuery.mockReset()
  projectQuery.mockReset().mockReturnValue({})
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

test('lists distinct project options from all available chats, including later pages', async () => {
  await expect(listAdminChatFilterOptions()).rejects.toMatchObject({ status: 401 })
  await login('demo_admin')
  const first = await listAdminChats({})
  const { projects } = await listAdminChatFilterOptions()
  expect(projects).toEqual([
    { project_id: 'demo-project-2', project_name: null },
    { project_id: 'demo-project-1', project_name: 'Исследовательский проект' },
    { project_id: 'demo-project-archived', project_name: null },
  ])
  expect(first.items.some(item => item.project_id === 'demo-project-archived')).toBe(false)
  const selected = await listAdminChats({ project_id: 'demo-project-archived' })
  expect(selected.items.map(item => item.chat_id)).toEqual(['demo-admin-chat-26'])
})

test('changing or clearing the project resets the cursor without discarding other filters', () => {
  const reduce = cursorFilters<AdminChatFilters>
  const filters = { q: 'переписка', user_id: 'demo_former', deleted: true }
  const page2 = reduce({ filters, cursors: [] }, { type: 'next', cursor: '10' })
  expect(page2.cursors).toEqual(['10'])
  const selected = reduce(page2, { type: 'filter', change: { project_id: 'demo-project-1' } })
  expect(selected).toEqual({ filters: { ...filters, project_id: 'demo-project-1' }, cursors: [] })
  const selectedPage2 = reduce(selected, { type: 'next', cursor: '10' })
  expect(reduce(selectedPage2, { type: 'filter', change: { project_id: undefined } }))
    .toEqual({ filters: { ...filters, project_id: undefined }, cursors: [] })
  expect(reduce(selectedPage2, { type: 'reset' })).toEqual({ filters: {}, cursors: [] })
})

test.each([['demo_mod', 'moderator'], ['demo_user', 'user']] as const)('rejects non-administrator %s', async (account, role) => {
  await login(account)
  await expect(listAdminChats({})).rejects.toMatchObject({ status: 403 })
  await expect(listAdminChatFilterOptions()).rejects.toMatchObject({ status: 403 })
  await expect(listChatOwners('')).rejects.toMatchObject({ status: 403 })
  await expect(getChatOwner('demo_user')).rejects.toMatchObject({ status: 403 })
  expect(activeCabinet(role, '/admin/chats')).toBeUndefined()
  expect(activeCabinet(role, '/admin/chats/demo-admin-chat-1')).toBeUndefined()
  expect(activeCabinet('administrator', '/admin/chats/demo-admin-chat-1')).toBeTruthy()
})

test('renders project names with an ID fallback, deletion states, owner labels and chat links', async () => {
  await login('demo_admin')
  const data = await listAdminChats({})
  const owner = await getChatOwner('demo_former')
  projectQuery.mockReturnValue({ isSuccess: true, data: await listAdminChatFilterOptions() })
  useQuery.mockImplementation(({ queryKey }) => queryKey[0] === 'adminChats' ? { data } :
    queryKey[2] === owner.user_id ? { isSuccess: true, data: owner } : { isError: true })
  const html = renderJournal()
  expect(html).toContain('href="/admin/chats/demo-admin-chat-1"')
  expect(html).toContain('Ирина Волкова')
  expect(html).toContain('demo_unknown')
  expect(html).toMatch(/<span[^>]*class="[^"]*muted[^"]*">—<\/span>/)
  expect(html).not.toContain('Личный чат')
  expect(html).toContain('Исследовательский проект')
  expect(html).toContain('demo-project-2')
  expect(html).not.toContain('demo-project-1')
  expect(html).toMatch(/<input[^>]*aria-label="Проект"[^>]*role="combobox"/)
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
  expect(html).toContain('Все проекты')
  expect(html).toMatch(/<button[^>]*disabled[^>]*><span>Сбросить<\/span><\/button>/)
})

test('keeps the journal and other filters available when project options fail', () => {
  useQuery.mockReturnValue({ data: { items: [] } })
  projectQuery.mockReturnValue({ isError: true, error: new ApiError('http', 500) })
  const html = renderJournal()
  expect(html).toContain('Не удалось загрузить список проектов')
  expect(html).toContain('Чаты не найдены')
  expect(html).toContain('Поиск чатов')
})
