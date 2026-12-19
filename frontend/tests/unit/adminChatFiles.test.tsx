import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { createMock } from '../../src/app/dev/authMock'
import { activeCabinet, adminChatsPath, sectionPath } from '../../src/app/router/navigation'
import { downloadAdminFile, getAdminChatFiles, previewAdminFile } from '../../src/features/adminChats/api/adminChatsApi'
import { AdminChatFilesPage } from '../../src/features/adminChats/components/AdminChatFilesPage'

const { useQuery } = vi.hoisted(() => ({ useQuery: vi.fn() }))
vi.mock('@tanstack/react-query', () => ({ useQuery, useQueryClient: () => ({}) }))

const origin = 'https://ui.test'
const chat = 'demo-admin-chat-3'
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

function renderFiles() {
  return renderToStaticMarkup(<MemoryRouter><AdminChatFilesPage user="demo_admin" id={chat} /></MemoryRouter>)
}

test('paginates files of a hidden chat and reads TXT, MD and binary originals', async () => {
  await login('demo_admin')
  const first = await getAdminChatFiles(chat)
  expect(first.items).toHaveLength(10)
  expect(first.next_cursor).toBeTruthy()
  const last = await getAdminChatFiles(chat, first.next_cursor)
  expect(last.items).toHaveLength(3)
  expect(last.next_cursor).toBeUndefined()
  const [md, txt, pdf] = first.items
  expect.assert(md && txt && pdf)
  expect(md.scope.chat_id).toBe(chat)
  await expect(previewAdminFile(md.file_id)).resolves.toContain('# Демонстрационное вложение')
  await expect(previewAdminFile(txt.file_id)).resolves.toContain('Строка для предпросмотра.')
  await expect(downloadAdminFile(pdf.file_id)).resolves.toBeInstanceOf(Blob)
  await expect(previewAdminFile(pdf.file_id)).rejects.toMatchObject({ status: 422 })
  await expect(downloadAdminFile('missing')).rejects.toMatchObject({ status: 404 })
  await expect(previewAdminFile('demo-admin-file-expired')).rejects.toMatchObject({ status: 410 })
})

test.each([['demo_mod', 'moderator'], ['demo_user', 'user']] as const)('rejects file access for %s', async (loginName, role) => {
  await login(loginName)
  const path = `${adminChatsPath}/${chat}/files`
  expect(sectionPath(path)).toBe(adminChatsPath)
  expect(activeCabinet(role, path)).toBeUndefined()
  expect(activeCabinet('administrator', path)).toBeTruthy()
  await expect(getAdminChatFiles(chat)).rejects.toMatchObject({ status: 403 })
  await expect(downloadAdminFile('demo-admin-file-' + chat)).rejects.toMatchObject({ status: 403 })
  await expect(previewAdminFile('demo-admin-file-' + chat)).rejects.toMatchObject({ status: 403 })
})

test('renders only the read-only file table, states and a link back to the chat', async () => {
  await login('demo_admin')
  await expect(getAdminChatFiles('demo-admin-chat-26')).resolves.toEqual({ items: [] })
  await expect(getAdminChatFiles('demo-admin-chat-expired')).rejects.toMatchObject({ status: 410 })
  useQuery.mockReturnValueOnce({ data: { items: [] } })
  expect(renderFiles()).toContain('У чата нет связанных файлов')
  useQuery.mockReturnValueOnce({ data: await getAdminChatFiles(chat) })
  const html = renderFiles()
  expect(html).toContain(`href="/admin/chats/${chat}"`)
  expect(html).toContain('К чату')
  expect(html).toContain('aria-label="Связанные файлы"')
  expect(html).toContain('Индексация')
  expect(html).toContain('OCR')
  expect(html).toContain('Страницы связанных файлов')
  expect(html).toContain('aria-label="Открыть Служебный материал.md"')
  expect(html).not.toContain('aria-label="Открыть Демонстрационный файл 3.pdf"')
  expect(html).toContain('aria-label="Скачать Демонстрационный файл 3.pdf"')
  expect(html).not.toMatch(/Загрузить|Удалить|Выбрать/)
})

test.each([403, 404, 410])('hides cached files and pagination on HTTP %s', async status => {
  await login('demo_admin')
  const data = await getAdminChatFiles(chat)
  useQuery.mockReturnValue({ isError: true, error: new ApiError('http', status), data })
  const html = renderFiles()
  expect(html).toContain(status === 410 ? 'Срок доступа к файлам истёк' : 'Файлы недоступны')
  expect(html).not.toContain('<table')
  expect(html).not.toContain('Страницы связанных файлов')
})
