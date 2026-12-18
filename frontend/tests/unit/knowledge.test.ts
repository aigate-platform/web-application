import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { createMock } from '../../src/app/dev/authMock'
import { clearCsrfToken, setCsrfToken } from '../../src/api/csrf'
import { knowledgeApi } from '../../src/features/knowledge/api/knowledgeApi'
import { activeCabinet } from '../../src/app/router/navigation'
import { matchesName } from '../../src/features/files/model/library'

const original = (name = 'Инструкция.txt') => new File(['Синтетический текст'], name, { type: 'text/plain' })
const loginNames = { user: 'demo_user', moderator: 'demo_mod', administrator: 'demo_admin' } as const
let mock: ReturnType<typeof createMock>

async function login(role: keyof typeof loginNames) {
  const response = await mock(new URL('https://ui.test/api/v1/auth/login'), {
    method: 'POST', body: JSON.stringify({ login: loginNames[role], password: 'Demo-Access-2026' }),
  })
  expect(response.status).toBe(200)
  setCsrfToken((await response.json()).csrf_token)
}

beforeEach(() => {
  mock = createMock()
  vi.stubGlobal('location', { origin: 'https://ui.test' })
  vi.stubGlobal('fetch', mock)
})

afterEach(() => {
  clearCsrfToken()
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

test('knowledge operations require a session', async () => {
  await expect(knowledgeApi.list()).rejects.toMatchObject({ status: 401 })
  await expect(knowledgeApi.info('unknown')).rejects.toMatchObject({ status: 401 })
  await expect(knowledgeApi.download('unknown')).rejects.toMatchObject({ status: 401 })
  await expect(mock(new URL('https://ui.test/api/v1/admin/knowledge'), { method: 'POST' }))
    .resolves.toMatchObject({ status: 401 })
  await expect(mock(new URL('https://ui.test/api/v1/admin/knowledge/unknown'), { method: 'DELETE' }))
    .resolves.toMatchObject({ status: 401 })
})

test.each(['user', 'moderator', 'administrator'] as const)('%s can read and download knowledge', async role => {
  await login(role)
  const page = await knowledgeApi.list()
  expect(page.items).toHaveLength(10)
  const first = page.items[0]
  expect.assert(first)
  expect(first.scope.kind).toBe('knowledge')
  await expect(knowledgeApi.info(first.file_id)).resolves.toEqual(first)
  await expect((await knowledgeApi.download(first.file_id)).text()).resolves.toBe('Синтетический документ базы знаний')
  const next = await knowledgeApi.list(page.next_cursor ?? undefined)
  expect(next.items).toHaveLength(10)
  const end = await knowledgeApi.list(next.next_cursor ?? undefined)
  expect(end.items).toHaveLength(3)
  expect(end.next_cursor).toBeUndefined()
  expect(new Set([...page.items, ...next.items, ...end.items].map(item => item.file_id)).size).toBe(23)
  expect(page.items.some(file => matchesName(file.filename, ' СПРАВКА 23 '))).toBe(false)
  expect(end.items.some(file => matchesName(file.filename, ' СПРАВКА 23 '))).toBe(true)
})

test.each([[0, [0]], [10, [10]], [11, [10, 1]], [25, [10, 10, 5]]] as const)(
  'knowledge paginates %i documents without duplicates', async (count, sizes) => {
    await login('administrator')
    const first = await knowledgeApi.list()
    const second = await knowledgeApi.list(first.next_cursor ?? undefined)
    const third = await knowledgeApi.list(second.next_cursor ?? undefined)
    const seed = [...first.items, ...second.items, ...third.items]
    for (const file of seed.slice(count)) await knowledgeApi.remove(file.file_id)
    for (let i = seed.length; i < count; i++) await knowledgeApi.upload(original('Файл ' + i + '.txt'))
    await login('user')
    const pages = []
    let cursor: string | undefined
    do {
      const page = await knowledgeApi.list(cursor)
      pages.push(page.items)
      cursor = page.next_cursor
    } while (cursor && pages.length <= sizes.length)
    expect(pages.map(page => page.length)).toEqual(sizes)
    expect(new Set(pages.flat().map(file => file.file_id)).size).toBe(count)
  },
)

test.each(['user', 'moderator'] as const)('%s cannot administer knowledge', async role => {
  await login(role)
  const [file] = (await knowledgeApi.list()).items
  expect.assert(file)
  expect(activeCabinet(role, '/admin/knowledge')).toBeUndefined()
  await expect(knowledgeApi.upload(original())).rejects.toMatchObject({ status: 403, dto: { code: 'FORBIDDEN' } })
  await expect(knowledgeApi.remove(file.file_id)).rejects.toMatchObject({ status: 403, dto: { code: 'FORBIDDEN' } })
  await expect(knowledgeApi.info(file.file_id)).resolves.toEqual(file)
})

test('administrator uploads, observes background statuses and deletes for all roles', async () => {
  vi.useFakeTimers({ toFake: ['Date'] })
  await login('administrator')
  expect(activeCabinet('administrator', '/admin/knowledge')).toBeDefined()
  const file = await knowledgeApi.upload(original())
  expect(file).toMatchObject({ text_status: 'queued', index_status: 'not_started' })
  vi.setSystemTime(Date.now() + 2000)
  await expect(knowledgeApi.info(file.file_id)).resolves.toMatchObject({
    text_status: 'processing', text_stage: 'extracting', index_status: 'not_started',
  })
  vi.setSystemTime(Date.now() + 3000)
  await expect(knowledgeApi.info(file.file_id)).resolves.toMatchObject({ text_status: 'ready', index_status: 'processing' })
  vi.setSystemTime(Date.now() + 4000)
  await expect(knowledgeApi.info(file.file_id)).resolves.toMatchObject({ text_status: 'ready', index_status: 'indexed' })
  await login('user')
  await expect((await knowledgeApi.download(file.file_id)).text()).resolves.toBe('Синтетический текст')
  await login('administrator')
  await knowledgeApi.remove(file.file_id)
  await login('moderator')
  await expect(knowledgeApi.info(file.file_id)).rejects.toMatchObject({ status: 404 })
  await expect(knowledgeApi.download(file.file_id)).rejects.toMatchObject({ status: 404 })
  expect((await knowledgeApi.list()).items.some(row => row.file_id === file.file_id)).toBe(false)
})

test('administrator writes require valid CSRF and show upload and processing failures', async () => {
  vi.useFakeTimers({ toFake: ['Date'] })
  await login('administrator')
  const [first] = (await knowledgeApi.list()).items
  expect.assert(first)
  setCsrfToken('wrong')
  await expect(knowledgeApi.upload(original())).rejects.toMatchObject({ status: 403, dto: { code: 'CSRF_INVALID' } })
  await expect(knowledgeApi.remove(first.file_id)).rejects.toMatchObject({ status: 403, dto: { code: 'CSRF_INVALID' } })
  await login('administrator')
  await expect(knowledgeApi.upload(original('script.exe'))).rejects.toMatchObject({ status: 415 })
  await expect(knowledgeApi.upload(new File([new Uint8Array(10_485_761)], 'large.txt')))
    .rejects.toMatchObject({ status: 413 })
  const extraction = await knowledgeApi.upload(original('ocr-error.pdf'))
  const indexing = await knowledgeApi.upload(original('index-error.txt'))
  vi.setSystemTime(Date.now() + 9000)
  await expect(knowledgeApi.info(extraction.file_id))
    .resolves.toMatchObject({ text_status: 'failed', index_status: 'not_started', error_message: 'Не удалось извлечь текст' })
  await expect(knowledgeApi.info(indexing.file_id))
    .resolves.toMatchObject({ text_status: 'ready', index_status: 'failed', error_message: 'Не удалось построить индекс' })
})
