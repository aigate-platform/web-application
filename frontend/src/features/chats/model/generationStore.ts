import { createDrafts } from '../../files/model/attachmentDrafts'
import { fileKey } from '../../files/api/filesApi'
import type { QueryClient } from '@tanstack/react-query'
import { messageOptions, withAnswer, withPrompt } from './useChatMessages'
import { ApiError } from '../../../api/errors'
import { chatsApi, type Choice, type Failure, type Message, type RequestState, type Send } from '../api/chatsApi'
import { available, uncertain } from '../lib/generation'
import { accessLost } from '../lib/messageHistory'
import { detail, historyKey, lists, modelsKey, requestKey } from './chatKeys'

type Attempt = { key: string, body: Send }
export interface Generation {
  phase: 'posting' | 'tracking' | 'uncertain' | 'failed' | 'completed' | 'denied' | 'busy'
  attempt?: Attempt
  requestId?: string
  messageId?: string
  prompt?: Message
  progressAt?: number
  status?: RequestState['status']
  error?: Failure
  result?: RequestState
  offline?: boolean
}

export function running(job?: Generation) {
  return !!job && ['posting', 'tracking', 'uncertain', 'busy'].includes(job.phase)
}

export function createGenerationStore(client: QueryClient, user: string) {
  const jobs = new Map<string, Generation>()
  const choices = new Map<string, Choice>()
  const timers = new Map<string, ReturnType<typeof setTimeout>>()
  const posts = new Map<string, AbortController>()
  // A stale list or card can still contain the last completed request.
  const finished = new Set<string>()
  const listeners = new Set<() => void>()
  let version = 0

  function emit() {
    version++
    listeners.forEach(fn => fn())
  }

  const drafts = createDrafts(client, user, emit, stop)

  function put(id: string, job: Generation) {
    jobs.set(id, job)
    emit()
  }

  function refresh(id: string) {
    for (const queryKey of [historyKey(user, id), detail(user, id), lists(user)]) {
      void client.invalidateQueries({ queryKey })
    }
  }

  function stop(id: string) {
    clearTimeout(timers.get(id))
    timers.delete(id)
    posts.get(id)?.abort()
    posts.delete(id)
    client.removeQueries({ queryKey: requestKey(user, id) })
    drafts.clear(id)
    choices.delete(id)
    put(id, { phase: 'denied' })
    void client.invalidateQueries({ queryKey: lists(user) })
  }

  function schedule(id: string, job: Generation, started = Date.now()) {
    // Skip missed ticks when a GET takes longer than one interval.
    const delay = 2000 - (Date.now() - started) % 2000
    timers.set(id, setTimeout(() => void poll(id, job), delay))
  }

  async function poll(id: string, job: Generation) {
    if (jobs.get(id) !== job || !job.requestId) return
    const request = job.requestId
    const started = Date.now()
    try {
      const result = await client.fetchQuery({
        queryKey: requestKey(user, id, request),
        queryFn: ({ signal }) => chatsApi.request(request, signal),
        retry: false, staleTime: 0, gcTime: 0,
      })
      if (jobs.get(id) !== job) return
      if (result.chat_id !== id || result.request_id !== request || result.error?.code === 'ACCESS_REVOKED') {
        stop(id)
        return
      }
      const next = { ...job, messageId: result.message_id, status: result.status, offline: false }
      if (result.status === 'completed' || result.status === 'failed') {
        finished.add(request)
        void client.invalidateQueries({ queryKey: fileKey(user, id) })
        timers.delete(id)
        if (result.status === 'completed') {
          client.setQueryData(messageOptions(user, id).queryKey, history => withAnswer(history, result))
          put(id, { phase: 'completed', result, requestId: request, prompt: job.prompt })
        } else {
          put(id, { ...next, phase: 'failed', error: result.error ?? { code: 'FAILED', message: '' } })
        }
        void client.invalidateQueries({ queryKey: modelsKey(user) })
        refresh(id)
        return
      }
      put(id, next)
      schedule(id, next, started)
    } catch (error) {
      if (jobs.get(id) !== job) return
      if (accessLost(error)) return stop(id)
      const next = { ...job, offline: true }
      put(id, next)
      schedule(id, next, started)
    }
  }

  function resume(id: string, request?: string | null) {
    const current = jobs.get(id)
    if (!request || finished.has(request) || current?.phase === 'denied' ||
        (running(current) && current?.phase !== 'busy')) return
    const job: Generation = { phase: 'tracking', requestId: request, progressAt: Date.now() + 350 }
    put(id, job)
    void poll(id, job)
  }

  async function checkBusy(id: string) {
    const current = jobs.get(id)
    if (current?.phase !== 'busy') return
    try {
      const chat = await client.fetchQuery({
        queryKey: detail(user, id), queryFn: ({ signal }) => chatsApi.get(id, signal), retry: false, staleTime: 0,
      })
      if (current !== jobs.get(id)) return
      if (chat.active_request_id && !finished.has(chat.active_request_id)) resume(id, chat.active_request_id)
      else {
        jobs.delete(id)
        emit()
        refresh(id)
      }
    } catch (error) {
      if (jobs.get(id) === current && accessLost(error)) stop(id)
    }
  }

  async function post(id: string, attempt: Attempt, technical = false) {
    const prompt: Message = {
      message_id: attempt.key, request_id: attempt.key, chat_id: id, role: 'user',
      text: attempt.body.text, created_at: new Date().toISOString(),
      author: { user_id: user, display_name: '', deleted: false },
      file_ids: attempt.body.file_ids, model_id: null, sources: [], warnings: [],
    }
    // Reconciliation may be confirming a prompt already present in history.
    const job: Generation = { phase: 'posting', attempt, prompt: technical ? undefined : prompt,
      progressAt: Date.parse(prompt.created_at) + 350 }
    const controller = new AbortController()
    posts.set(id, controller)
    put(id, job)
    try {
      const accepted = await chatsApi.send(id, attempt.body, attempt.key, controller.signal)
      if (jobs.get(id) !== job) return false
      if (accepted.chat_id !== id || !accepted.request_id || !accepted.message_id) throw new ApiError('invalid-response')
      const confirmed = { ...prompt, message_id: accepted.message_id, request_id: accepted.request_id,
        created_at: accepted.accepted_at }
      const next: Generation = { ...job, phase: 'tracking', requestId: accepted.request_id, prompt: confirmed,
        messageId: accepted.message_id, status: accepted.status }
      client.setQueryData(messageOptions(user, id).queryKey, history => withPrompt(history, confirmed))
      drafts.accepted(id, attempt.body.file_ids, attempt.body.text, attempt.body.skill_ids)
      put(id, next)
      refresh(id)
      if (accepted.status === 'completed' || accepted.status === 'failed') void poll(id, next)
      else schedule(id, next)
      return true
    } catch (error) {
      if (jobs.get(id) !== job) return false
      const dto = error instanceof ApiError ? error.dto : undefined
      if (accessLost(error) || dto?.code === 'ACCESS_REVOKED') stop(id)
      else if (uncertain(error) || (technical && dto?.code !== 'IDEMPOTENCY_CONFLICT')) {
        put(id, { phase: 'uncertain', attempt })
        refresh(id)
      } else if (dto?.code === 'CHAT_BUSY') {
        put(id, { phase: 'busy', error: dto })
        void checkBusy(id)
      } else {
        put(id, { phase: 'failed', attempt, error: dto ?? { code: 'FAILED', message: 'Не удалось отправить сообщение.' } })
        void client.invalidateQueries({ queryKey: modelsKey(user) })
      }
      return false
    } finally {
      if (posts.get(id) === controller) posts.delete(id)
    }
  }

  function choose(id: string, choice: Choice) {
    choices.set(id, choice)
    emit()
  }

  return {
    subscribe(fn: () => void) {
      listeners.add(fn)
      return () => { listeners.delete(fn) }
    },
    snapshot: () => version,
    job: (id: string) => jobs.get(id),
    choice: (id: string) => choices.get(id),
    moveChoice(target: string, choice: Choice) {
      choices.delete('')
      choose(target, choice)
    },
    drafts, choose, resume, stop, checkBusy,
    finished: (request: string) => finished.has(request),
    reset(id: string) {
      if (jobs.get(id)?.phase === 'denied') {
        jobs.delete(id)
        emit()
      }
    },
    send(id: string, body: Send, writable: boolean) {
      const job = jobs.get(id)
      if (!id || !writable || body.file_ids.some(drafts.removed) || body.skill_ids.some(drafts.skillUnavailable) ||
          !body.text.trim() || running(job) || job?.phase === 'denied' ||
          !available(client.getQueryData(modelsKey(user)), body.model)) return Promise.resolve(false)
      return post(id, { key: crypto.randomUUID(), body: structuredClone(body) })
    },
    reconcile(id: string, writable: boolean) {
      const job = jobs.get(id)
      if (!writable || job?.phase !== 'uncertain' || !job.attempt) return Promise.resolve(false)
      return post(id, job.attempt, true)
    },
    dispose() {
      drafts.dispose()
      jobs.clear()
      choices.clear()
      finished.clear()
      timers.forEach(timer => clearTimeout(timer))
      timers.clear()
      posts.forEach(controller => controller.abort())
      posts.clear()
      client.removeQueries({ queryKey: ['chats', user, 'request'] })
    },
  }
}
