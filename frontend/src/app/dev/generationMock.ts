import type { filesMock } from './filesMock'
import type { Chat, Message, Send, Catalog, RequestState } from '../../features/chats/api/chatsApi'
import { available } from '../../features/chats/lib/generation'

const errors: Record<string, string> = {
  '/quota': 'QUOTA_EXCEEDED', '/model': 'NO_ELIGIBLE_MODEL', '/context': 'CONTEXT_LIMIT_EXCEEDED',
  '/provider': 'PROVIDER_ERROR', '/timeout': 'DEADLINE_EXCEEDED', '/dlp': 'DLP_UNAVAILABLE',
  '/attachment': 'FILE_EXTRACTION_FAILED', '/access': 'ACCESS_REVOKED',
}
const phases = ['preparing', 'extracting', 'retrieving', 'compressing', 'masking', 'checking_quota',
  'generating', 'restoring'] as const

export function generationMock(user: string, rows: Chat[], history: Map<string, Message[]>,
  files: ReturnType<typeof filesMock>, ownsSkill: (id: string) => boolean,
) {
  const models: Catalog = {
    auto_available: true,
    items: ['А', 'Б', 'В'].map((name, i) => ({
      display_name: 'Модель ' + name, model_id: ['external-demo', 'local-llm-8b', 'offline-demo'][i]!,
      provider: 'Синтетический провайдер', deployment_type: i === 1 ? 'local' : 'external',
      available: i !== 2, context_window: 8192, max_input_tokens: 4096, price_rub_per_token: 0,
    })),
  }
  const jobs = new Map<string, { state: RequestState, body: Send }>()
  const keys = new Map<string, string>()
  const error = (status: number, code: string, message = 'Синтетический ответ') =>
    Response.json({ code, message, trace_id: 'mock-generation' }, { status })

  function register(chat: Chat, body: Send, request_id: string = crypto.randomUUID()) {
    const accepted_at = new Date().toISOString()
    const message_id = crypto.randomUUID()
    const chat_id = chat.chat_id
    const state: RequestState = { request_id, message_id, chat_id, status: 'queued', model_id: null,
      accepted_at, updated_at: accepted_at, warnings: [] }
    jobs.set(request_id, { state, body })
    chat.active_request_id = request_id
    chat.updated_at = accepted_at
    history.get(chat_id)!.push({ chat_id, request_id, message_id, created_at: accepted_at, role: 'user',
      text: body.text, author: { user_id: user, display_name: 'Демо', deleted: false },
      file_ids: body.file_ids, sources: [], warnings: [], model_id: null })
    return state
  }

  function tick() {
    for (const { state, body } of jobs.values()) {
      if (state.status === 'completed' || state.status === 'failed') continue
      const chat = rows.find(row => row.chat_id === state.chat_id)
      if (!chat) continue
      const cmd = body.text.trim()
      const elapsed = Date.now() - Date.parse(state.accepted_at)
      const steps = cmd === '/slow' ? phases : ['preparing', 'generating', 'restoring'] as const
      const index = Math.floor(elapsed / (cmd === '/slow' ? 3000 : 1800))
      state.updated_at = new Date().toISOString()
      const stage = steps[index]
      if (elapsed < 1000) continue
      if (stage) {
        state.status = stage
        continue
      }
      chat.active_request_id = null
      chat.updated_at = state.updated_at
      const code = files.failed(body.file_ids) ? 'FILE_EXTRACTION_FAILED' : Object.hasOwn(errors, cmd) ? errors[cmd] : undefined
      if (code) {
        state.status = 'failed'
        state.error = { code, message: 'Синтетическая ошибка' }
        if (cmd === '/access') {
          rows.splice(rows.indexOf(chat), 1)
          history.delete(chat.chat_id)
        }
        continue
      }
      state.status = 'completed'
      state.model_id = body.model.mode === 'auto' ? 'local-llm-8b' : body.model.model_id
      state.usage = { input_tokens: 10, output_tokens: 20, kind: 'estimated' }
      if (cmd === '/warning') state.warnings = [{ code: 'RESTORE_INCOMPLETE',
        message: 'Некоторые данные не удалось восстановить в исходном виде.' }]
      if (cmd === '/disable') {
        const selected = models.items.find(m => m.model_id === state.model_id)
        if (selected) selected.available = false
        models.auto_available = false
      }
      state.answer = { chat_id: chat.chat_id, message_id: crypto.randomUUID(), request_id: state.request_id,
        text: cmd === '/long' ? 'Пример длинного ответа.\n\n'.repeat(40) : 'Синтетический ответ на сообщение «' + body.text + '».',
        role: 'assistant', created_at: state.updated_at, model_id: state.model_id,
        author: null, file_ids: [], sources: [], warnings: state.warnings }
      history.get(chat.chat_id)!.push(state.answer)
    }
  }

  const active = rows.find(chat => chat.active_request_id)
  if (active) register(active, { text: '/slow', model: { mode: 'auto' }, file_ids: [], skill_ids: [] }, 'active')

  return (url: URL, init: RequestInit) => {
    tick()
    const id = decodeURIComponent(url.pathname.split('/')[4] ?? '')
    if (url.pathname === '/api/v1/models' && init.method === 'GET') return Response.json(models)
    if (url.pathname.startsWith('/api/v1/requests/') && init.method === 'GET') {
      const job = jobs.get(id)
      if (!job || !history.has(job.state.chat_id)) return error(404, 'NOT_FOUND')
      return Response.json(job.state)
    }
    if (!url.pathname.endsWith('/messages') || init.method !== 'POST') return
    const chat = rows.find(row => row.chat_id === id)
    if (!chat) return error(404, 'NOT_FOUND')
    if (!chat.can_write) return error(403, 'FORBIDDEN')
    const key = new Headers(init.headers).get('Idempotency-Key')
    const body: Send = JSON.parse(String(init.body))
    if (!key || !body.text?.trim() || !body.model || !Array.isArray(body.skill_ids) || !Array.isArray(body.file_ids))
      return error(422, 'VALIDATION_ERROR')
    const compound = JSON.stringify([id, key])
    const prior = jobs.get(keys.get(compound) ?? '')
    if (prior && JSON.stringify(prior.body) !== JSON.stringify(body)) return error(409, 'IDEMPOTENCY_CONFLICT')
    if (!prior && chat.active_request_id) return error(409, 'CHAT_BUSY')
    if (!prior && !available(models, body.model)) return error(422, 'MODEL_UNAVAILABLE')
    if (!prior) {
      if (new Set(body.skill_ids).size !== body.skill_ids.length ||
        body.skill_ids.some(id => typeof id !== 'string' || !id || !ownsSkill(id))) {
        return error(422, 'VALIDATION_ERROR', 'Проверьте выбранные скиллы. Один из них недоступен или выбран дважды.')
      }
      const rejected = files.begin(chat, body.file_ids)
      if (rejected) return rejected
    }
    const state = prior?.state ?? register(chat, body)
    keys.set(compound, state.request_id)
    if (!prior) {
      rows.splice(rows.indexOf(chat), 1)
      rows.unshift(chat)
      if (body.text === '/uncertain') throw new TypeError('Синтетический обрыв после принятия')
    }
    const { request_id, message_id, chat_id, status, accepted_at } = state
    return Response.json({ request_id, message_id, chat_id, status, accepted_at }, { status: 202 })
  }
}
