import type { Incident, IncidentDetail, IncidentFilterOptions, ServiceChat } from '../../features/incidents/api/incidentsApi'
import type { Message } from '../../features/chats/api/chatsApi'
import { incidentAttachmentId, serviceChatFiles } from './serviceChatFiles.fixtures'
import { serviceContextRecords } from './serviceContext.fixtures'

const noStore = { 'Cache-Control': 'no-store' }

function mockAuthor(userId: string): NonNullable<Message['author']> {
  return { user_id: userId, display_name: `Демо-пользователь ${userId.slice('demo-user-'.length)}`, deleted: false }
}

const incidents = Array.from({ length: 46 }, (_, index): Incident => {
  const number = index + 1
  const technicalError = index % 5 === 3
  const userId = `demo-user-${index % 9 + 1}`
  const modelNumber = index % 3 + 1
  const modelId = technicalError && index % 2 === 1 ? null :
    index === 1 ? `demo-model-${'long-identifier-'.repeat(6)}v2` :
      index === 40 ? 'demo-model-disabled' : `demo-model-${modelNumber}`
  return {
    incident_id: `demo-incident-${number}`,
    request_id: `demo-request-${number}`,
    chat_id: `demo-chat-${number}`,
    user_id: userId,
    user_display_name: userId === 'demo-user-4' ? null : mockAuthor(userId).display_name,
    model_id: modelId,
    model_display_name: modelId === 'demo-model-disabled' ? 'Архивная модель (отключена)' :
      modelId && index !== 1 ? `Демо-модель ${modelNumber}` : null,
    created_at: new Date(Date.UTC(2026, 11, 19, 16 - 4 * index, 21, 7)).toISOString(),
    kind: technicalError ? 'technical_error' : 'masking',
    replacement_count: technicalError ? 0 : index % 6 + 1,
    rule_ids: technicalError ? [] : index === 1 ?
      ['demo-dlp-rule', `demo-dlp-${'long-rule-identifier-'.repeat(6)}v2`] : ['demo-dlp-rule'],
    error_code: technicalError ? 'DLP_UNAVAILABLE' : null,
    delivery: technicalError || index % 7 === 0 ? 'not_sent' :
      index % 4 === 1 ? 'attempted_unknown' : 'provider_responded',
  }
})

export function getMockIncidentFilterOptions() {
  const users = new Map<string, string | null>()
  const models = new Map<string, string | null>()
  const rules = new Set<string>()
  for (const item of incidents) {
    users.set(item.user_id, item.user_display_name)
    if (item.model_id) models.set(item.model_id, item.model_display_name)
    item.rule_ids.forEach(id => rules.add(id))
  }
  const options: IncidentFilterOptions = {
    users: Array.from(users, ([user_id, display_name]) => ({ user_id, display_name })),
    models: Array.from(models, ([model_id, display_name]) => ({ model_id, display_name })),
    rules: Array.from(rules, rule_id => ({ rule_id })),
  }
  return Response.json(options, { headers: noStore })
}

export function listMockIncidents({ searchParams: params }: URL) {
  const cursor = params.get('cursor')
  const limit = Number(params.get('limit') ?? 20)
  const from = params.get('from')
  const to = params.get('to')
  const start = from === null ? -Infinity : Date.parse(from)
  const end = to === null ? Infinity : Date.parse(to)
  const kind = params.get('kind')
  const userId = params.get('user_id')
  const modelId = params.get('model_id')
  const ruleId = params.get('rule_id')
  const rows = incidents.filter(item => {
    const timestamp = Date.parse(item.created_at)
    return timestamp >= start && timestamp <= end && (kind === null || item.kind === kind) &&
      (userId === null || item.user_id === userId) && (modelId === null || item.model_id === modelId) &&
      (ruleId === null || item.rule_ids.includes(ruleId))
  })
  const index = cursor === null ? -1 : rows.findIndex(item => cursor === item.incident_id)
  if (Number.isNaN(start) || Number.isNaN(end) || start > end ||
      (kind !== null && kind !== 'masking' && kind !== 'technical_error') ||
      !Number.isInteger(limit) || limit < 1 || limit > 100 || (cursor !== null && index < 0)) {
    return Response.json({ code: 'VALIDATION_ERROR', message: 'Синтетический ответ', trace_id: 'mock-incidents' }, { status: 400 })
  }
  const items = rows.slice(index + 1, index + 1 + limit)
  return Response.json({
    items, next_cursor: index + 1 + limit < rows.length ? items.at(-1)?.incident_id : undefined,
  }, { headers: { 'Cache-Control': 'no-store' } })
}

function incidentDetail(id: string): IncidentDetail | undefined {
  const index = incidents.findIndex(item => item.incident_id === id)
  const incident = incidents[index]
  if (!incident) return

  const chatAvailable = index % 7 !== 3
  return {
    incident,
    chat_available: chatAvailable,
    context_available: index % 3 !== 2 && incident.kind === 'masking',
    original_message: chatAvailable && index % 5 !== 2 ? {
      message_id: `demo-incident-message-${index + 1}`,
      chat_id: incident.chat_id,
      request_id: incident.request_id,
      role: 'user',
      text: 'Синтетическое исходное сообщение.\nПроверьте демонстрационную запись.',
      author: mockAuthor(incident.user_id),
      model_id: null,
      created_at: incident.created_at,
      file_ids: [],
      sources: [],
      warnings: [],
    } : null,
  }
}

const mockError = (status: number, code: string) => Response.json({
  code, message: 'Синтетический ответ', trace_id: 'mock-incidents',
}, { status, headers: noStore })

export function getMockIncident(id: string) {
  const detail = incidentDetail(id)
  return detail ? Response.json(detail, { headers: noStore }) : mockError(404, 'NOT_FOUND')
}

function mockIncidentProject(id: string) {
  return id === 'demo-incident-2'
    ? { project_id: 'demo-project-1', project_name: 'Исследовательский проект' }
    : { project_id: null, project_name: null }
}

function mockFiles(detail: IncidentDetail) {
  const { incident } = detail
  if (incident.incident_id === 'demo-incident-3') return []
  return serviceChatFiles(incident.chat_id, mockIncidentProject(incident.incident_id).project_id, incidentAttachmentId(incident.chat_id))
}

function mockMessages(detail: IncidentDetail): Message[] {
  if (detail.incident.incident_id === 'demo-incident-3') return []
  const { incident, original_message } = detail
  const now = Date.parse(incident.created_at)
  return Array.from({ length: 64 }, (_, step): Message => {
    if (step === 12 && original_message) return original_message
    const user = step % 2 === 0
    return {
      message_id: `${incident.chat_id}-history-${step}`, chat_id: incident.chat_id,
      request_id: `${incident.chat_id}-request-${Math.floor(step / 2)}`, role: user ? 'user' : 'assistant',
      text: user ? `Уточнение к демонстрационному запросу ${step + 1}.` : `**Ответ ${step + 1}.**\n\n- Пункт демо-ответа\n- Детали обсуждения`,
      author: user ? mockAuthor(incident.user_id) : null,
      model_id: user ? null : incident.model_id ?? 'demo-model-1',
      created_at: new Date(now + (step - 12) * 70_000).toISOString(),
      file_ids: step === 14 ? [incidentAttachmentId(incident.chat_id)] : [], sources: [],
      warnings: step === 15 ? [{ code: 'RESTORE_INCOMPLETE', message: 'Синтетическое предупреждение' }] : [],
    }
  })
}

function mockContext(detail: IncidentDetail, params: URLSearchParams) {
  if (!detail.context_available) return mockError(410, 'GONE')
  const { incident } = detail
  const count = incident.incident_id === 'demo-incident-1' ? 23 : incident.incident_id === 'demo-incident-2' ? 0 : 1
  const start = Number(params.get('cursor') ?? 0)
  const limit = Number(params.get('limit') ?? 20)
  if (!Number.isInteger(start) || start < 0 || start > count ||
    !Number.isInteger(limit) || limit < 1 || limit > 100) return mockError(400, 'VALIDATION_ERROR')
  const end = Math.min(start + limit, count)
  const items = serviceContextRecords({
    requestId: incident.request_id, checkPrefix: incident.incident_id, createdAt: incident.created_at,
    modelId: incident.model_id, count: end - start, start,
  })
  return Response.json({ items, next_cursor: end < count ? String(end) : undefined }, { headers: noStore })
}

export function mockIncidentMaterial(id: string, operation: string, params: URLSearchParams, file?: string, action?: string) {
  const detail = incidentDetail(id)
  if (!detail) return mockError(404, 'NOT_FOUND')
  if (operation === 'context') return mockContext(detail, params)
  if (!detail.chat_available) return mockError(410, 'GONE')
  const { incident } = detail
  if (operation === 'chat') {
    const deleted = id === 'demo-incident-2'
    const chat: ServiceChat = {
      chat_id: incident.chat_id, title: 'Демонстрационная служебная переписка', ...mockIncidentProject(id),
      owner_id: incident.user_id, deleted_at: deleted ? '2026-12-19T17:00:00Z' : null,
      deleted_by: deleted ? incident.user_id : null, purge_after: deleted ? '2027-01-18T17:00:00Z' : null,
    }
    return Response.json(chat, { headers: noStore })
  }
  if (operation === 'files') {
    const files = mockFiles(detail)
    if (!file) {
      const start = Number(params.get('cursor') ?? 0)
      const limit = Number(params.get('limit') ?? 20)
      if (!Number.isInteger(start) || start < 0 || start > files.length ||
        !Number.isInteger(limit) || limit < 1 || limit > 100) return mockError(400, 'VALIDATION_ERROR')
      const end = start + limit
      return Response.json({
        items: files.slice(start, end).map(item => item.info),
        next_cursor: end < files.length ? String(end) : undefined,
      }, { headers: noStore })
    }
    const item = files.find(item => item.info.file_id === file)
    if (!item) return mockError(404, 'NOT_FOUND')
    if (action === 'preview' && !['text/plain', 'text/markdown'].includes(item.info.media_type)) {
      return mockError(422, 'UNSUPPORTED_FILE_TYPE')
    }
    return new Response(item.text, { headers: {
      ...noStore, 'Content-Type': action === 'preview' ? 'text/plain' : 'application/octet-stream',
    } })
  }
  const messages = mockMessages(detail)
  const cursor = Number(params.get('cursor') ?? messages.length)
  const limit = Number(params.get('limit') ?? 20)
  if (!Number.isInteger(cursor) || cursor < 0 || cursor > messages.length ||
    !Number.isInteger(limit) || limit < 1 || limit > 100) return mockError(400, 'VALIDATION_ERROR')
  const start = Math.max(0, cursor - limit)
  return Response.json({
    items: messages.slice(start, cursor), next_cursor: start > 0 ? String(start) : undefined,
  }, { headers: noStore })
}
