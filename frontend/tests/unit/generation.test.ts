import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { filesApi } from '../../src/features/files/api/filesApi'
import { skillsApi } from '../../src/features/skills/api/skillsApi'
import { messageOptions } from '../../src/features/chats/model/useChatMessages'
import { orderedMessages } from '../../src/features/chats/lib/messageHistory'
import { InfiniteQueryObserver, QueryClient } from '@tanstack/react-query'
import { createMock } from '../../src/app/dev/authMock'
import { clearCsrfToken, setCsrfToken } from '../../src/api/csrf'
import { chatsApi, type Send } from '../../src/features/chats/api/chatsApi'
import { available, failureText, modelName, progressAnchor, stages } from '../../src/features/chats/lib/generation'
import { createGenerationStore } from '../../src/features/chats/model/generationStore'
import { modelsKey } from '../../src/features/chats/model/chatKeys'

const user = 'demo_user'
const a = user + '-0'
const b = user + '-1'
const body = (text: string): Send => ({ text, model: { mode: 'auto' }, file_ids: [], skill_ids: [] })
let client: QueryClient
let store: ReturnType<typeof createGenerationStore>
let transport: ReturnType<typeof createMock>
const calls: { url: URL, init: RequestInit }[] = []
const posts = () => calls.filter(({ init }) => init.method === 'POST')
const polls = () => calls.filter(({ url }) => url.pathname.includes('/requests/'))
const advance = (ms: number) => vi.advanceTimersByTimeAsync(ms)

beforeEach(async () => {
  vi.useFakeTimers()
  client = new QueryClient()
  transport = createMock()
  vi.stubGlobal('location', { origin: 'https://ui.test' })
  vi.stubGlobal('fetch', (url: URL, init: RequestInit) => {
    calls.push({ url, init })
    return transport(url, init)
  })
  const login = await transport(new URL('https://ui.test/api/v1/auth/login'), {
    method: 'POST', body: JSON.stringify({ login: user, password: 'Demo-Access-2026' }),
  })
  setCsrfToken((await login.json()).csrf_token)
  client.setQueryData(modelsKey(user), await chatsApi.models())
  store = createGenerationStore(client, user)
})

afterEach(() => {
  store.dispose()
  client.clear()
  calls.length = 0
  clearCsrfToken()
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

test('one synchronous lock per chat, independent polling, CSRF and UUID', async () => {
  const first = store.send(a, body('one'), true)
  expect(await store.send(a, body('two'), true)).toBe(false)
  expect(await store.send(b, body('parallel'), true)).toBe(true)
  expect(await first).toBe(true)
  expect(posts()).toHaveLength(2)
  const headers = new Headers(posts()[0]!.init.headers)
  expect(headers.get('X-CSRF-Token')).toBeTruthy()
  expect(headers.get('Idempotency-Key')).toMatch(/^[a-f0-9-]{36}$/)
  await advance(1999)
  expect(polls()).toHaveLength(0)
  await advance(1)
  expect(polls()).toHaveLength(2)
  await advance(4000)
  expect(store.job(a)?.phase).toBe('completed')
  expect(store.job(b)?.phase).toBe('completed')
  await advance(6000)
  expect(polls()).toHaveLength(6)
  expect(posts()).toHaveLength(2)
})

test('a submitted prompt is available before POST resolves, then uses its canonical ID once', async () => {
  const history = messageOptions(user, b)
  const observer = new InfiniteQueryObserver(client, history)
  const unsubscribe = observer.subscribe(() => {})
  try {
    await observer.refetch()
    const draft = store.drafts.get(b)
    draft.text = 'optimistic prompt'
    const send = store.send(b, body(draft.text), true)
    const posting = store.job(b)
    expect(posts()).toHaveLength(1)
    expect(posting?.phase).toBe('posting')
    expect(posting?.progressAt).toBe(Date.now() + 350)
    expect(posting?.prompt?.text).toBe(draft.text)
    expect(draft.text).toBe('optimistic prompt')
    expect(progressAnchor([], posting)).toBeUndefined()
    expect(progressAnchor([posting!.prompt!], posting)).toBe(posting!.prompt!.message_id)

    expect(await send).toBe(true)
    const accepted = store.job(b)
    expect(draft.text).toBe('')
    expect(accepted?.prompt?.message_id).toBe(accepted?.messageId)
    expect(accepted?.prompt?.message_id).not.toBe(posting?.prompt?.message_id)
    expect(accepted?.progressAt).toBe(posting?.progressAt)
    const rows = () => orderedMessages(client.getQueryData(history.queryKey)?.pages ?? [])
    expect(rows().filter(row => row.text === 'optimistic prompt')).toHaveLength(1)
    expect(progressAnchor(rows(), accepted)).toBe(accepted?.messageId)
    await observer.refetch()
    expect(rows().filter(row => row.text === 'optimistic prompt')).toHaveLength(1)
    await advance(6000)
    expect(progressAnchor(rows(), accepted)).toBeUndefined()
    expect(progressAnchor(rows(), store.job(b))).toBeUndefined()
    expect(rows().filter(row => row.request_id === accepted?.requestId).map(row => row.role)).toEqual(['user', 'assistant'])
  } finally { unsubscribe() }
})

test('a rejected POST drops the optimistic prompt and retains the draft', async () => {
  const draft = store.drafts.get(b)
  draft.text = 'rejected prompt'
  vi.stubGlobal('fetch', (url: URL, init: RequestInit) => init.method === 'POST'
    ? Promise.resolve(Response.json({ code: 'MODEL_UNAVAILABLE', message: 'Model unavailable', trace_id: 'test' }, { status: 422 }))
    : transport(url, init))
  const send = store.send(b, body(draft.text), true)
  expect(store.job(b)?.prompt?.text).toBe(draft.text)
  expect(await send).toBe(false)
  expect(store.job(b)).toMatchObject({ phase: 'failed' })
  expect(store.job(b)?.prompt).toBeUndefined()
  expect(draft.text).toBe('rejected prompt')
})

test('no text, no write access or unavailable model prevents POST', async () => {
  expect(await store.send(a, body('  '), true)).toBe(false)
  expect(await store.send(a, body('x'), false)).toBe(false)
  expect(await store.send(a, { ...body('x'), model: { mode: 'manual', model_id: 'offline-demo' } }, true)).toBe(false)
  expect(posts()).toHaveLength(0)
})

test('choice persists per chat, unavailable model is never replaced', async () => {
  const model = { mode: 'manual', model_id: 'external-demo' } as const
  store.choose(a, model)
  await store.send(a, { ...body('/disable'), model }, true)
  await advance(6000)
  const models = await chatsApi.models()
  expect(store.job(a)?.result?.answer?.model_id).toBe(model.model_id)
  expect(store.choice(a)).toEqual(model)
  expect(store.choice(b)).toBeUndefined()
  expect(available(models, model)).toBe(false)
  expect(available(models, { mode: 'auto' })).toBe(false)
  expect(modelName(models, model.model_id)).toBe('Модель А')
  expect(modelName(models, 'historical')).toBe('historical')
})

test('uncertain POST preserves immutable body, key and ordering until explicit reconciliation', async () => {
  const { file_id } = await filesApi.upload(a, new File(['x'], 'demo.txt'))
  const skill = await skillsApi.create({ name: 'Инструкция', text: 'Текст скилла' })
  calls.length = 0
  const original = { ...body('/uncertain'), skill_ids: [skill.skill_id, user + '-skill-1'], file_ids: [file_id] }
  await store.send(a, original, true)
  original.skill_ids.reverse()
  expect(store.job(a)?.phase).toBe('uncertain')
  await skillsApi.remove(skill.skill_id)
  store.drafts.forgetSkill(skill.skill_id)
  await advance(8000)
  expect(await store.send(a, body('new'), true)).toBe(false)
  expect(posts()).toHaveLength(1)
  await store.reconcile(a, true)
  await advance(10)
  expect(posts()).toHaveLength(2)
  const [first, second] = posts()
  expect(first!.init.body).toEqual(second!.init.body)
  expect(new Headers(first!.init.headers).get('Idempotency-Key')).toEqual(new Headers(second!.init.headers).get('Idempotency-Key'))
  expect(store.job(a)?.phase).toBe('completed')
  expect((await chatsApi.messages(a)).items.filter(x => x.text === '/uncertain')).toHaveLength(1)
})

test('same key returns previous IDs, changed payload conflicts, new key is busy', async () => {
  const original = { ...body('one'), skill_ids: [user + '-skill-1', user + '-skill-2'] }
  const first = await chatsApi.send(a, original, 'same')
  expect(await chatsApi.send(a, original, 'same')).toEqual(first)
  for (const change of [{ text: 'changed' }, { skill_ids: [...original.skill_ids].reverse() }, { model: { mode: 'manual' as const, model_id: 'external-demo' } }]) {
    await expect(chatsApi.send(a, { ...original, ...change }, 'same')).rejects.toMatchObject({
      status: 409, dto: { code: 'IDEMPOTENCY_CONFLICT' },
    })
  }
  await store.send(a, body('different'), true)
  await advance(10)
  expect(store.job(a)?.requestId).toBe(first.request_id)
  expect(store.job(a)?.phase).toBe('tracking')
})

test('ordered draft skills stay isolated by chat and clear only after an accepted project send', async () => {
  const projectChat = user + '-44'
  const first = await skillsApi.info(user + '-skill-2')
  const second = await skillsApi.info(user + '-skill-1')
  const { file_id } = await filesApi.upload(projectChat, new File(['original'], 'file.txt'))
  const expected = [first.skill_id, second.skill_id]
  store.drafts.setSkills(projectChat, [first, second, first])
  store.drafts.setSkills(a, [second])
  const draft = store.drafts.get(projectChat)
  draft.text = '  Исходный текст  '
  const request = { ...body(draft.text), file_ids: [file_id], skill_ids: expected }
  vi.stubGlobal('fetch', (url: URL, init: RequestInit) => init.method === 'POST'
    ? Promise.resolve(Response.json({ code: 'MODEL_UNAVAILABLE', message: 'Test failure', trace_id: 'test' }, { status: 422 }))
    : transport(url, init))
  expect(await store.send(projectChat, request, true)).toBe(false)
  expect(draft.skills.map(item => item.skill_id)).toEqual(expected)
  expect(draft.text).toBe(request.text)
  vi.stubGlobal('fetch', (url: URL, init: RequestInit) => {
    calls.push({ url, init })
    return transport(url, init)
  })
  expect(await store.send(projectChat, request, true)).toBe(true)
  expect(JSON.parse(String(posts().at(-1)?.init.body))).toEqual(request)
  expect(draft.skills).toEqual([])
  expect(draft.text).toBe('')
  expect(store.drafts.get(a).skills.map(item => item.skill_id)).toEqual([second.skill_id])
  expect((await chatsApi.messages(projectChat)).items.at(-1)).toMatchObject({ text: request.text, file_ids: [file_id] })
})

test('remount recovers active request without sending again', async () => {
  await store.send(a, body('/slow'), true)
  store.dispose()
  store = createGenerationStore(client, user)
  const chat = await chatsApi.get(a)
  store.resume(a, chat.active_request_id)
  store.resume(a, chat.active_request_id)
  await advance(1)
  expect(polls()).toHaveLength(1)
  const seen = new Set()
  for (let n = 0; n < 13; n++) {
    const current = store.job(a)
    if (current?.phase === 'tracking') seen.add(current.status)
    await advance(2000)
  }
  expect([...seen]).toEqual(Object.keys(stages))
  expect(posts()).toHaveLength(1)
  expect(store.job(a)?.phase).toBe('completed')
})

test('warning is a completed response with the actual model', async () => {
  await store.send(a, body('/warning'), true)
  await advance(6000)
  expect(store.job(a)?.result).toMatchObject({ status: 'completed', answer: {
    model_id: 'local-llm-8b', warnings: [{ code: 'RESTORE_INCOMPLETE' }],
  } })
})

test.each([
  ['/quota', 'QUOTA_EXCEEDED'], ['/model', 'NO_ELIGIBLE_MODEL'], ['/context', 'CONTEXT_LIMIT_EXCEEDED'],
  ['/attachment', 'FILE_EXTRACTION_FAILED'], ['/timeout', 'DEADLINE_EXCEEDED'],
  ['/provider', 'PROVIDER_ERROR'], ['/dlp', 'DLP_UNAVAILABLE'],
])('terminal error %s requires a new explicit send', async (text, code) => {
  await store.send(a, body(text), true)
  await advance(10000)
  const failed = store.job(a)!
  expect(failed.error?.code).toBe(code)
  expect(failureText(failed.error!)).not.toContain('Синтетическая')
  expect(posts()).toHaveLength(1)
  expect(polls()).toHaveLength(3)
  await store.send(a, failed.attempt!.body, true)
  expect(store.job(a)?.attempt?.key).not.toBe(failed.attempt?.key)
  expect(posts()).toHaveLength(2)
})

test('revocation hides data and stops polling', async () => {
  await store.send(a, body('/access'), true)
  await advance(12000)
  expect(store.job(a)).toEqual({ phase: 'denied' })
  expect(polls()).toHaveLength(3)
  await expect(chatsApi.messages(a)).rejects.toMatchObject({ status: 404 })
})

test('session teardown and deletion stop tracking', async () => {
  await store.send(a, body('/slow'), true)
  await store.send(b, body('/slow'), true)
  store.stop(a)
  await advance(2100)
  expect(polls()).toHaveLength(1)
  store.dispose()
  await advance(8000)
  expect(polls()).toHaveLength(1)
})

test('no overlapping polls while one is pending and no late work after disposal', async () => {
  await store.send(a, body('test'), true)
  let release!: () => void
  const spy = vi.spyOn(chatsApi, 'request').mockImplementation(() =>
    new Promise((_, reject) => { release = () => reject(new Error('offline')) }))
  try {
    await advance(8000)
    expect(spy).toHaveBeenCalledTimes(1)
    store.dispose()
    release()
    await advance(5000)
    expect(spy).toHaveBeenCalledTimes(1)
    expect(store.job(a)).toBeUndefined()
  } finally { spy.mockRestore() }
})

test('temporary polling outage does not resend a message', async () => {
  await store.send(a, body('ok'), true)
  const spy = vi.spyOn(chatsApi, 'request').mockRejectedValueOnce(new Error('offline'))
  try {
    await advance(2000)
    expect(store.job(a)?.offline).toBe(true)
    await advance(6000)
    expect(store.job(a)?.phase).toBe('completed')
    expect(posts()).toHaveLength(1)
  } finally { spy.mockRestore() }
})

test('successive sends retain every loaded row through POST, polling and sliding cursor pages', async () => {
  const observer = new InfiniteQueryObserver(client, messageOptions(user, b))
  const ids = () => orderedMessages(observer.getCurrentResult().data?.pages ?? []).map(row => row.message_id)
  const snapshots: string[][] = []
  const unsubscribe = observer.subscribe(() => snapshots.push(ids()))
  try {
    await observer.refetch()
    await observer.fetchNextPage()
    expect(ids()).toHaveLength(40)
    for (const text of ['one', 'two', 'three']) {
      const previous = ids()
      snapshots.length = 0
      await store.send(b, body(text), true)
      await advance(10)
      const pending = [...previous, store.job(b)!.messageId!]
      expect(ids()).toEqual(pending)
      await advance(4000)
      expect(ids()).toEqual(pending)
      await advance(2000)
      const answer = store.job(b)!.result!.answer!
      const expected = [...pending, answer.message_id]
      expect(ids()).toEqual(expected)
      for (const snapshot of snapshots) {
        expect(snapshot.slice(0, previous.length)).toEqual(previous)
        expect(new Set(snapshot).size).toBe(snapshot.length)
      }
      await observer.refetch()
      expect(ids()).toEqual(expected)
    }
    while (observer.getCurrentResult().hasNextPage) await observer.fetchNextPage()
    expect(ids()).toHaveLength(71)
  } finally { unsubscribe() }
})

test('an answer survives a stale history response and replacement of the generation job', async () => {
  const observer = new InfiniteQueryObserver(client, messageOptions(user, a))
  const unsubscribe = observer.subscribe(() => {})
  const rows = () => orderedMessages(observer.getCurrentResult().data?.pages ?? [])
  const spy = vi.spyOn(chatsApi, 'messages')
  try {
    await observer.refetch()
    await store.send(a, body('first'), true)
    await advance(5)
    const stale = { items: rows() }
    spy.mockResolvedValue(stale)
    await advance(6000)
    const answer = store.job(a)!.result!.answer!
    expect(rows()).toEqual([...stale.items, answer])
    const next = store.send(a, body('second'), true)
    expect(rows()).toEqual([...stale.items, answer])
    await next
    await advance(2000)
    expect(rows()).toEqual([...stale.items, answer, store.job(a)!.prompt])
    spy.mockRestore()
    await advance(4100)
    expect(rows().map(item => item.role)).toEqual(['user', 'assistant', 'user', 'assistant', 'user', 'assistant'])
    expect(rows().filter(item => item.message_id === answer.message_id)).toHaveLength(1)
  } finally {
    spy.mockRestore()
    unsubscribe()
  }
})
