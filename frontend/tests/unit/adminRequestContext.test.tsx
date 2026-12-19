import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { createMock } from '../../src/app/dev/authMock'
import { activeCabinet, adminChatsPath, sectionPath } from '../../src/app/router/navigation'
import { getAdminMessages, getAdminRequestContext } from '../../src/features/adminChats/api/adminChatsApi'
import { AdminRequestContextPage } from '../../src/features/adminChats/components/AdminRequestContextPage'

const { useQuery } = vi.hoisted(() => ({ useQuery: vi.fn() }))
vi.mock('@tanstack/react-query', () => ({ useQuery }))

const origin = 'https://ui.test'
const chat = 'demo-admin-chat-3'
const request = chat + '-request-21'
let transport: ReturnType<typeof createMock>

beforeEach(() => {
  transport = createMock()
  vi.stubGlobal('location', { origin })
  vi.stubGlobal('fetch', transport)
  useQuery.mockReset()
})
afterEach(() => vi.unstubAllGlobals())

async function login(account: string) {
  const result = await transport(new URL('/api/v1/auth/login', origin), {
    method: 'POST', body: JSON.stringify({ login: account, password: 'Demo-Access-2026' }),
  })
  expect(result.status).toBe(200)
}

function renderContext() {
  return renderToStaticMarkup(<MemoryRouter>
    <AdminRequestContextPage user="demo_admin" chatId={chat} requestId={request} />
  </MemoryRouter>)
}

test('reads paginated context by the request ID stored in a chat message', async () => {
  await login('demo_admin')
  const messages = await getAdminMessages(chat)
  const message = messages.items.find(item => item.role === 'user' && item.request_id === request)
  expect.assert(message)
  const first = await getAdminRequestContext(message.request_id)
  expect(first.items).toHaveLength(20)
  expect(first.next_cursor).toBeTruthy()
  const last = await getAdminRequestContext(message.request_id, first.next_cursor)
  expect(last.items).toHaveLength(3)
  expect(last.next_cursor).toBeUndefined()
  expect([...first.items, ...last.items].every(item => item.request_id === request)).toBe(true)
  expect(first.items.slice(0, 3).map(item => item.delivery)).toEqual(['not_sent', 'attempted_unknown', 'provider_responded'])
  await expect(getAdminRequestContext(chat + '-request-19')).resolves.toEqual({ items: [] })
  await expect(getAdminRequestContext(chat + '-request-20')).rejects.toMatchObject({ status: 410 })
  await expect(getAdminRequestContext(chat)).rejects.toMatchObject({ status: 404 })
})

test.each([['demo_mod', 'moderator'], ['demo_user', 'user']] as const)('rejects request context for %s', async (account, role) => {
  await login(account)
  const path = `${adminChatsPath}/${chat}/requests/${request}/context`
  expect(sectionPath(path)).toBe(adminChatsPath)
  expect(activeCabinet(role, path)).toBeUndefined()
  expect(activeCabinet('administrator', path)).toBeTruthy()
  await expect(getAdminRequestContext(request)).rejects.toMatchObject({ status: 403 })
})

test('renders shared context checks, fragments and a link back to the chat', async () => {
  await login('demo_admin')
  const page = await getAdminRequestContext(request)
  useQuery.mockReturnValueOnce({ data: page })
  const html = renderContext()
  expect(html).toContain(`href="/admin/chats/${chat}"`)
  expect(html).toContain('К чату')
  expect(html).toContain('Проверка DLP № 20')
  expect(html).toContain('Фрагменты контекста')
  expect(html).toContain('&lt;demo&gt; &amp; текст.')
  expect(html).toContain('Страницы обработанного контекста')
  useQuery.mockReturnValueOnce({ data: { items: [] } })
  expect(renderContext()).toContain('Записей обработанного контекста нет')
})

test.each([403, 404, 410])('hides cached context on HTTP %s', async status => {
  await login('demo_admin')
  const data = await getAdminRequestContext(request)
  useQuery.mockReturnValue({ isError: true, error: new ApiError('http', status), data })
  const html = renderContext()
  expect(html).toContain(status === 410 ? 'Срок доступа к контексту истёк' : 'Контекст недоступен')
  expect(html).not.toContain('Фрагменты контекста')
  expect(html).not.toContain('Страницы обработанного контекста')
})
