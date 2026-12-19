import type { DragEvent } from 'react'
import { fileDropHandlers } from '../../src/features/files/lib/fileDrop'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { InfiniteQueryObserver, QueryClient } from '@tanstack/react-query'
import { createMock } from '../../src/app/dev/authMock'
import { clearCsrfToken, setCsrfToken } from '../../src/api/csrf'
import { chatsApi } from '../../src/features/chats/api/chatsApi'
import { modelsKey } from '../../src/features/chats/model/chatKeys'
import { createGenerationStore } from '../../src/features/chats/model/generationStore'
import { filesApi, fileKey, type Settings } from '../../src/features/files/api/filesApi'
import { canDelete, fileListOptions } from '../../src/features/files/model/useFiles'
import { formatSize, inScope, processing, validate, needsRefresh } from '../../src/features/files/lib/files'
import { filePage, nextFileCursor } from '../../src/features/files/model/filePages'

const user = 'demo_user'
const chat = user + '-0'
const other = user + '-1'
const file = (name = 'report.txt') => new File(['<b>demo</b>'], name)
const body = (file_ids: string[], text = 'test') => ({ text, model: { mode: 'auto' as const }, file_ids, skill_ids: [] })
let client: QueryClient
let settings: Settings
let store: ReturnType<typeof createGenerationStore>
const posts: string[] = []
const fileLists: string[] = []
let login: (name: string) => Promise<void>

beforeEach(async () => {
  const mock = createMock()
  vi.stubGlobal('location', { origin: 'https://ui.test' })
  vi.stubGlobal('fetch', (url: URL, init: RequestInit) => {
    if (init.method === 'POST') posts.push(url.pathname.slice(7))
    if (init.method === 'GET' && url.pathname === '/api/v1/files') fileLists.push(url.search)
    return mock(url, init)
  })
  login = async name => {
    const response = await mock(new URL('https://ui.test/api/v1/auth/login'), {
      method: 'POST', body: JSON.stringify({ login: name, password: 'Demo-Access-2026' }),
    })
    setCsrfToken((await response.json()).csrf_token)
  }
  await login(user)
  client = new QueryClient()
  client.setQueryData(modelsKey(user), await chatsApi.models())
  store = createGenerationStore(client, user)
  settings = await filesApi.settings()
})

afterEach(() => {
  store.dispose()
  client.clear()
  posts.length = 0
  fileLists.length = 0
  clearCsrfToken()
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

test('no chat or upload before submit, including removal and invalid selection', () => {
  const drafts = store.drafts
  drafts.add('', [file('bad.exe')], settings)
  expect(drafts.get('').items).toHaveLength(0)
  drafts.add('', [file()], settings)
  drafts.remove('', drafts.get('').items[0]!)
  expect(drafts.get('').items).toHaveLength(0)
  expect(posts).toEqual([])
})

test('new chat picker stays empty even with personal files cached and never requests an unscoped list', async () => {
  const uploaded = await filesApi.upload(other, file())
  const cached = await client.fetchInfiniteQuery(fileListOptions(user))
  expect(cached.pages[0]?.items).toContainEqual(uploaded)
  fileLists.length = 0
  posts.length = 0

  const picker = new InfiniteQueryObserver(client, fileListOptions(user, null))
  const unsubscribe = picker.subscribe(() => {})
  try {
    expect(picker.getCurrentResult()).toMatchObject({ data: undefined, fetchStatus: 'idle' })
    const result = await picker.refetch()
    expect(result.error).toMatchObject({ kind: 'invalid-request' })
    expect(fileLists).toEqual([])
    expect(posts).toEqual([])
  } finally { unsubscribe() }
})

test('existing chat picker lists only its own files and supports an empty chat', async () => {
  const uploaded = await filesApi.upload(other, file())
  const empty = await client.fetchInfiniteQuery(fileListOptions(user, { chat_id: chat }))
  const filled = await client.fetchInfiniteQuery(fileListOptions(user, { chat_id: other }))
  expect(empty.pages[0]?.items).toEqual([])
  expect(filled.pages[0]?.items).toEqual([uploaded])
  expect(fileLists.map(value => new URLSearchParams(value).get('chat_id'))).toEqual([chat, other])
})

test('settings from API control extension, byte and count limits', () => {
  for (const ext of settings.supported_extensions) expect(validate([file('A.' + ext.toUpperCase())], 0, settings)).toBeUndefined()
  expect(validate([file('bad.exe')], 0, settings)).toBeTruthy()
  expect(validate([file()], 9, settings)).toBeUndefined()
  expect(validate([file()], 10, settings)).toBe('Максимум вложений — 10')
  settings.file_limits.max_file_bytes = 4
  expect(validate([file()], 0, settings)).toBeTruthy()
  settings.file_limits.max_file_bytes = 50
  settings.file_limits.max_user_bytes = 2 * file().size
  expect(validate([file(), file()], 0, settings)).toBeUndefined()
  settings.file_limits.max_user_bytes--
  expect(validate([file(), file()], 0, settings)).toBe('Превышена квота хранения')
})

test('formats sizes using decimal bytes, KB, MB and GB', () => {
  expect(formatSize(999)).toBe('999 Б')
  expect(formatSize(1_000)).toBe('1 КБ')
  expect(formatSize(1_000_000)).toBe('1 МБ')
  expect(formatSize(10_000_000)).toBe('10 МБ')
  expect(formatSize(1_000_000_000)).toBe('1 ГБ')
  expect(formatSize(20_000_000_000)).toBe('20 ГБ')
})

test('accepts a file at 10 million bytes and rejects one byte over the limit', async () => {
  const exact = new File([new Uint8Array(10_000_000)], 'exact.txt')
  const over = new File([new Uint8Array(10_000_001)], 'over.txt')
  expect(validate([exact], 0, settings)).toBeUndefined()
  expect(validate([over], 0, settings)).toBe('Максимальный размер файла — 10 МБ')
  await expect(filesApi.upload(chat, exact)).resolves.toMatchObject({ size_bytes: 10_000_000 })
  await expect(filesApi.upload(chat, over)).rejects.toMatchObject({ status: 413, dto: { code: 'FILE_TOO_LARGE' } })
})
test('submit once, preserve order and original IDs through OCR, history and repeat', async () => {
  vi.useFakeTimers()
  const drafts = store.drafts
  drafts.get('').text = 'test'
  drafts.add('', [file('scan.pdf'), file('scan.pdf'), file('file.md'), file('file.csv')], settings)
  const create = async () => (await chatsApi.create()).chat_id
  const prepared = drafts.prepare('', create)
  expect(await drafts.prepare('', create)).toBeUndefined()
  const { target, ids } = (await prepared)!
  expect(new Set(ids).size).toBe(4)
  expect(drafts.get(target).text).toBe('test')
  expect(drafts.get('').items).toHaveLength(0)
  expect(await store.send(target, body(ids), true)).toBe(true)
  expect(posts).toEqual(['/chats', ...Array(4).fill('/files'), '/chats/' + target + '/messages'])
  expect(drafts.get(target).items).toHaveLength(0)
  expect(processing(await filesApi.info(ids[0]!))).toContain('Распознавание текста (OCR)')
  await vi.advanceTimersByTimeAsync(6100)
  expect(store.job(target)?.phase).toBe('completed')
  await drafts.restore(target, ids, 'test')
  expect(drafts.get(target).items.map(i => i.info?.file_id)).toEqual(ids)
  await store.send(target, body(ids, 'next'), true)
  await vi.advanceTimersByTimeAsync(6100)
  expect((await chatsApi.messages(target)).items.map(m => m.file_ids)).toEqual([ids, [], ids, []])
  expect(posts.filter(p => p === '/files')).toHaveLength(4)
})

test('partial failure retains new chat, prompt and successful files, no automatic retry', async () => {
  const drafts = store.drafts
  drafts.get('').text = 'test'
  drafts.add('', [file(), file('network.txt')], settings)
  let id = ''
  expect(await drafts.prepare('', async () => id = (await chatsApi.create()).chat_id)).toBeUndefined()
  const draft = drafts.get(id)
  const original = draft.items[0]!.info!.file_id
  expect(draft.text).toBe('test')
  expect(draft.items[1]?.error).toContain('не подтверждена')
  expect(await drafts.prepare(id)).toBeUndefined()
  expect(posts).toEqual(['/chats', '/files', '/files'])
  drafts.retry(id, draft.items[1]!)
  await vi.waitFor(() => expect(draft.items[1]!.info).toBeDefined())
  const result = await drafts.prepare(id)
  expect(result?.ids[0]).toBe(original)
  expect(await store.send(id, body(result!.ids), true)).toBe(true)
  expect(posts).toEqual(['/chats', '/files', '/files', '/files', '/chats/' + id + '/messages'])
})

test('ambiguous chat creation keeps local draft without automatic retry', async () => {
  store.drafts.add('', [file()], settings)
  const create = vi.fn(async () => { throw new TypeError() })
  expect(await store.drafts.prepare('', create)).toBeUndefined()
  expect(create).toHaveBeenCalledTimes(1)
  expect(store.drafts.get('').items[0]?.file?.name).toBe('report.txt')
  expect(posts).toHaveLength(0)
})

test('drafts and file cache are isolated, removing an attachment leaves the original intact', async () => {
  const drafts = store.drafts
  drafts.add(chat, [file('note.md')], settings)
  const item = drafts.get(chat).items[0]!
  expect(drafts.get(other).items).toHaveLength(0)
  await vi.waitFor(() => expect(item.info).toBeDefined())
  const id = item.info!.file_id
  drafts.remove(chat, item)
  expect(await filesApi.preview(id)).toBe('<b>demo</b>')
  expect(await (await filesApi.download(id)).text()).toBe('<b>demo</b>')
  expect(client.getQueryData(fileKey(user, chat, id))).toBeDefined()
  store.stop(chat)
  expect(client.getQueryData(fileKey(user, chat, id))).toBeUndefined()
  await login('demo_mod')
  await expect(filesApi.info(id)).rejects.toMatchObject({ status: 404 })
})

test('removal while uploading frees the queue and ignores late completion', async () => {
  vi.useFakeTimers()
  const drafts = store.drafts
  drafts.add(chat, [file('slow.txt'), file('slow.txt'), file('slow.txt'), file('four.txt')], settings)
  const draft = drafts.get(chat)
  await vi.advanceTimersByTimeAsync(1)
  expect(posts).toHaveLength(3)
  expect(await drafts.prepare(chat)).toBeUndefined()
  drafts.remove(chat, draft.items[0]!)
  await vi.advanceTimersByTimeAsync(3000)
  expect(draft.items.map(item => item.info?.filename)).toEqual(['slow.txt', 'slow.txt', 'four.txt'])
  expect(client.getQueriesData({ queryKey: fileKey(user, chat) })).toHaveLength(3)
})

test('losing access during first upload prevents message submission and cache refill', async () => {
  vi.useFakeTimers()
  const drafts = store.drafts
  drafts.add('', [file('slow.txt')], settings)
  const preparing = drafts.prepare('', async () => chat)
  await vi.advanceTimersByTimeAsync(1)
  store.stop(chat)
  await vi.advanceTimersByTimeAsync(3000)
  expect(await preparing).toBeUndefined()
  expect(client.getQueriesData({ queryKey: fileKey(user, chat) })).toEqual([])
  expect(drafts.get(chat).items).toHaveLength(0)
  expect(posts).toEqual(['/files'])
})

test('foreign chat, project, read-only and unsupported preview are rejected', async () => {
  const info = await filesApi.upload(chat, file('demo.png'))
  expect(inScope(info, other)).toBe(false)
  const project = { ...info, scope: { kind: 'project' as const, project_id: 'p' } }
  expect(inScope(project, chat, 'p')).toBe(true)
  expect(inScope(project, chat, 'q')).toBe(false)
  await expect(filesApi.preview(info.file_id)).rejects.toMatchObject({ status: 422 })
  await expect(chatsApi.send(other, body([info.file_id]), 'key')).rejects.toMatchObject({ status: 422 })
  await expect(filesApi.upload(user + '-6', file())).rejects.toMatchObject({ status: 403 })
})

test.each([['quota.txt', 'FILE_QUOTA_EXCEEDED'], ['protected.pdf', 'UNSUPPORTED_FILE'],
  ['test.exe', 'UNSUPPORTED_FILE']])('rejects %s', async (name, code) => {
  await expect(filesApi.upload(chat, file(name))).rejects.toMatchObject({ dto: { code } })
})

test('extraction failure preserves message and supports editing without reupload', async () => {
  vi.useFakeTimers()
  const info = await filesApi.upload(chat, file('ocr-error.pdf'))
  await store.send(chat, body([info.file_id]), true)
  await vi.advanceTimersByTimeAsync(6100)
  expect(store.job(chat)?.error?.code).toBe('FILE_EXTRACTION_FAILED')
  expect((await filesApi.info(info.file_id)).text_status).toBe('failed')
  await store.drafts.restore(chat, [info.file_id], 'test')
  expect(store.drafts.get(chat).items[0]?.info?.file_id).toBe(info.file_id)
  expect(posts.filter(p => p === '/files')).toHaveLength(1)
})

test('personal library uses cursor, chat filter and current user only', async () => {
  expect((await filesApi.list()).items).toEqual([])
  for (let i = 0; i < 11; i++) await filesApi.upload(i ? chat : other, file())
  const first = await filesApi.list()
  expect(first.items).toHaveLength(10)
  expect(first.next_cursor).toBeTruthy()
  const next = await filesApi.list(undefined, first.next_cursor)
  expect(new Set([...first.items, ...next.items].map(f => f.file_id)).size).toBe(11)
  expect((await filesApi.list({ chat_id: other })).items).toHaveLength(1)
  await login('demo_mod')
  expect((await filesApi.list()).items).toEqual([])
  expect((await filesApi.projects()).items).toEqual([])
})

test.each(['personal', 'project'] as const)('%s pages handle 0, 10, 11 and 25 files', async kind => {
  const project = kind === 'project'
  const scope = project ? { project_id: 'project' } : { chat_id: chat }
  if (project) {
    const seed = (await filesApi.list(scope)).items[0]!
    await filesApi.remove(seed.file_id)
  }
  let uploaded = 0
  for (const [count, sizes] of [[0, [0]], [10, [10]], [11, [10, 1]], [25, [10, 10, 5]]] as const) {
    while (uploaded < count) {
      uploaded++
      await filesApi.upload(project ? user + '-44' : chat, file('file-' + uploaded + '.txt'))
    }
    const pages = []
    let cursor: string | undefined
    do {
      const page = await filesApi.list(scope, cursor)
      pages.push(page.items)
      cursor = page.next_cursor
    } while (cursor && pages.length <= sizes.length)
    expect(pages.map(page => page.length)).toEqual(sizes)
    const rows = pages.flat()
    expect(new Set(rows.map(row => row.file_id)).size).toBe(count)
    expect(filePage(rows, 0).items).toEqual(pages[0])
    expect(filePage(rows, 2).items).toEqual(pages.at(-1))
    expect(filePage(rows, 0).items).toEqual(pages[0])
  }
  expect(nextFileCursor({ next_cursor: 'visited' }, undefined, undefined, [undefined, 'visited'])).toBeUndefined()
})

test('reuse is local, scoped, unique and limited including existing attachments', async () => {
  const info = await filesApi.upload(chat, file())
  const second = await filesApi.upload(chat, file())
  const { attach, get } = store.drafts
  expect(attach('', [info], 1)).toBe(false)
  expect(attach(other, [info], 1)).toBe(false)
  expect(attach(chat, [info, info], 2)).toBe(false)
  expect(attach(chat, [info], 1)).toBe(true)
  expect(attach(chat, [info], 2)).toBe(false)
  expect(attach(chat, [second], 1)).toBe(false)
  expect(get(chat).items).toHaveLength(1)
  expect((await store.drafts.prepare(chat))?.ids).toEqual([info.file_id])
  expect(posts).toEqual(['/files', '/files'])
})

test('deletion removes draft and metadata but keeps the message and blocks stale reuse', async () => {
  const info = await filesApi.upload(chat, file())
  const id = info.file_id
  await store.send(chat, body([id]), true)
  store.drafts.attach(chat, [info], 1)
  expect(canDelete(info)).toBe(true)
  await filesApi.remove(id)
  store.drafts.forget(id)
  expect((await filesApi.list()).items).toEqual([])
  expect((await chatsApi.messages(chat)).items.some(m => m.file_ids.includes(id))).toBe(true)
  expect(store.drafts.get(chat).items).toEqual([])
  expect(client.getQueryData(fileKey(user, chat, id))).toBeUndefined()
  expect(store.drafts.attach(chat, [info], 1)).toBe(false)
  await expect(filesApi.info(id)).rejects.toMatchObject({ status: 404 })
})

test('project access and deletion follow membership, not system role', async () => {
  await expect(filesApi.list({ project_id: 'foreign' })).rejects.toMatchObject({ status: 403 })
  for (const project of (await filesApi.projects()).items) {
    const scope = { project_id: project.project_id }
    const info = (await filesApi.list(scope)).items[0]!
    expect(canDelete(info)).toBe(false)
    expect(store.drafts.attach(chat, [info], 1, 'other')).toBe(false)
    expect(canDelete(info, project)).toBe(project.my_role !== 'viewer')
    if (project.my_role === 'viewer') {
      await expect(filesApi.remove(info.file_id)).rejects.toMatchObject({ status: 403 })
      expect(await filesApi.preview(info.file_id)).toBeTruthy()
    } else {
      expect(store.drafts.attach(project.project_id, [info], 1, project.project_id)).toBe(true)
      await filesApi.remove(info.file_id)
      expect((await filesApi.list(scope)).items).toEqual([])
    }
  }
})

test('refresh follows OCR and indexing after generation, stops at terminal state', async () => {
  vi.useFakeTimers()
  const info = await filesApi.upload(chat, file('scan.pdf'))
  expect(needsRefresh(info, false)).toBe(false)
  expect(needsRefresh(info, true)).toBe(true)
  await store.send(chat, body([info.file_id]), true)
  expect((await filesApi.info(info.file_id)).text_stage).toBe('ocr')
  await vi.advanceTimersByTimeAsync(6100)
  expect(store.job(chat)?.phase).toBe('completed')
  expect(needsRefresh((await filesApi.list()).items[0]!, false)).toBe(true)
  await vi.advanceTimersByTimeAsync(4000)
  const ready = await filesApi.info(info.file_id)
  expect(ready.index_status).toBe('indexed')
  expect(needsRefresh(ready, false)).toBe(false)
})

test.each(['txt', 'md'])('IT-17: %s preview preserves unicode, markup and original bytes, enforces access', async ext => {
  const text = 'Кириллица\n\n<script>window.xss=1</script>\n<img src=x onerror="alert(1)">'
  const original = new File([text], 'пример.' + ext)
  const { file_id } = await filesApi.upload(chat, original)
  expect(await filesApi.preview(file_id)).toBe(text)
  expect(await (await filesApi.download(file_id)).arrayBuffer()).toEqual(await original.arrayBuffer())
  await login('demo_mod')
  await expect(filesApi.preview(file_id)).rejects.toMatchObject({ status: 404 })
  await login(user)
  await filesApi.remove(file_id)
  await expect(filesApi.preview(file_id)).rejects.toMatchObject({ status: 404 })
})

function dragEvent(types: string[], files: File[] = [], inside = true) {
  const target = {}
  return {
    currentTarget: { contains: (node: unknown) => inside && node === target },
    target, relatedTarget: null, preventDefault: vi.fn(), dataTransfer: { types, files },
  } as unknown as DragEvent<HTMLDivElement>
}

test('one multi-file drop in the initial chat only populates a local draft', () => {
  const show = vi.fn()
  const add = vi.fn((files: File[]) => store.drafts.add('', files, settings))
  const handlers = fileDropHandlers(true, show, add)
  const event = dragEvent(['Files'], [file(), file('bad.exe'), file('scan.pdf')])
  handlers.onDragEnter(event)
  handlers.onDragOver(event)
  expect(show).toHaveBeenLastCalledWith(true)
  expect(add).not.toHaveBeenCalled()
  handlers.onDrop(event)
  expect(show).toHaveBeenLastCalledWith(false)
  expect(add).toHaveBeenCalledTimes(1)
  expect(store.drafts.get('').items.map(i => i.file?.name)).toEqual(['report.txt', 'scan.pdf'])
  expect(store.drafts.get('').notice).toContain('bad.exe')
  expect(posts).toEqual([])
})

test('dragging between descendants keeps the overlay until leaving the conversation', () => {
  const show = vi.fn()
  const handlers = fileDropHandlers(true, show, vi.fn())
  const event = dragEvent(['Files'])
  handlers.onDragEnter(event)
  handlers.onDragLeave({ ...event, relatedTarget: event.target })
  expect(show).toHaveBeenCalledTimes(1)
  handlers.onDragLeave(event)
  expect(show).toHaveBeenLastCalledWith(false)
})

test('text, URLs and file events from portals do not trigger the chat drop zone', () => {
  const show = vi.fn()
  const add = vi.fn()
  const handlers = fileDropHandlers(true, show, add)
  for (const event of [dragEvent(['text/plain']), dragEvent(['text/uri-list']), dragEvent(['Files'], [file()], false)]) {
    handlers.onDragOver(event)
    handlers.onDrop(event)
    expect(event.preventDefault).not.toHaveBeenCalled()
  }
  expect(show).not.toHaveBeenCalledWith(true)
  expect(add).not.toHaveBeenCalled()
})

test('read-only chat prevents browser navigation without accepting files', () => {
  const show = vi.fn()
  const add = vi.fn()
  const handlers = fileDropHandlers(false, show, add)
  const event = dragEvent(['Files'], [file()])
  handlers.onDragOver(event)
  handlers.onDrop(event)
  expect(event.preventDefault).toHaveBeenCalledTimes(2)
  expect(show).not.toHaveBeenCalledWith(true)
  expect(add).not.toHaveBeenCalled()
})

test('a drop respects remaining attachment slots and does not overwrite existing files', () => {
  settings.file_limits.max_attachments = 2
  store.drafts.add('', [file()], settings)
  const handlers = fileDropHandlers(true, vi.fn(), files => store.drafts.add('', files, settings))
  handlers.onDrop(dragEvent(['Files'], [file('new.md'), file('extra.pdf')]))
  expect(store.drafts.get('').items.map(i => i.file?.name)).toEqual(['report.txt', 'new.md'])
  expect(store.drafts.get('').notice).toContain('2')
  expect(posts).toEqual([])
})
