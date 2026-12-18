import { filesMock } from './filesMock'
import { generationMock } from './generationMock'
import { seedMessages } from './chatMessages.fixtures'
import type { Chat, Hit } from '../../features/chats/api/chatsApi'
import type { Settings } from '../../features/files/api/filesApi'
import { validTitle } from '../../features/chats/model/chatKeys'

function seed(user: string, ownsSkill: (id: string) => boolean, settings?: Settings) {
  const titles = ['Перенос встречи', 'Итоги спринта', 'Письмо команде', 'Подготовка презентации', 'Обсуждение требований']
  const rows: Chat[] = Array.from({ length: 64 }, (_, i) => {
    const date = new Date(Date.now() - i * 86400000).toISOString()
    return {
      chat_id: user + '-' + i, title: titles[i] ?? (i === 5 ? 'Подробный план подготовки материалов к обсуждению результатов квартала'
        : i < 44 ? 'Планирование задач ' + i : 'Проектная заметка ' + i),
      created_at: date, updated_at: date, project_id: i < 44 ? null : 'project',
      active_request_id: i === 4 ? 'active' : null, can_write: i !== 6,
    }
  })
  const messages = new Map(rows.map((chat, i) => [chat.chat_id, seedMessages(chat, user, i)]))
  const files = filesMock(rows, user, settings)
  return { rows, messages, files, generation: generationMock(user, rows, messages, files, ownsSkill) }
}

export function createChatsMock(ownsSkill: (user: string, id: string) => boolean, settings?: Settings) {
  const users = new Map<string, ReturnType<typeof seed>>()
  return (user: string, url: URL, init: RequestInit) => {
    const data = users.get(user) ?? seed(user, id => ownsSkill(user, id), settings)
    users.set(user, data)
    if (url.pathname === '/api/v1/projects' || url.pathname.startsWith('/api/v1/files') || url.pathname === '/api/v1/settings/client')
      return data.files.handle(url, init)
    const response = data.generation(url, init)
    if (response) return response
    const { rows, messages } = data
    const id = decodeURIComponent(url.pathname.split('/')[4] ?? '')
    const error = (status: number, code: string) =>
      Response.json({ code, message: 'Синтетический ответ', trace_id: 'mock-chat' }, { status })
    const history = url.pathname.split('/')[5] === 'messages'
    if (init.method === 'GET' && (history || !id || id === 'search')) {
      const q = url.searchParams.get('q')?.toLowerCase()
      const offset = Number(url.searchParams.get('cursor'))
      const limit = Number(url.searchParams.get('limit') ?? 20)
      if (!Number.isInteger(offset) || offset < 0 || !Number.isInteger(limit) || limit < 1 || limit > 100)
        return error(422, 'VALIDATION_ERROR')
      if (history) {
        const all = messages.get(id)
        if (!all) return error(404, 'NOT_FOUND')
        const end = Math.max(0, all.length - offset)
        return Response.json({ items: all.slice(Math.max(0, end - limit), end),
          next_cursor: end > limit ? String(offset + limit) : undefined })
      }
      const items: (Chat | Hit)[] = []
      if (!id) items.push(...rows.filter(row => row.project_id === null))
      else {
        if (!q) return error(422, 'VALIDATION_ERROR')
        // Project hits first exercise a fully filtered first page.
        for (const { chat_id, title, project_id } of [...rows].reverse()) {
          if (title.toLowerCase().includes(q)) items.push({ chat_id, title, project_id, snippet: '', message_id: null })
          for (const { text, message_id } of messages.get(chat_id) ?? []) {
            if (text.toLowerCase().includes(q)) items.push({ chat_id, title, project_id, snippet: text, message_id })
          }
        }
      }
      return Response.json({ items: items.slice(offset, offset + limit),
        next_cursor: offset + limit < items.length ? String(offset + limit) : undefined })
    }
    if (history) throw new TypeError('Нет локального обработчика')
    const now = new Date().toISOString()
    const title = typeof init.body === 'string' ? JSON.parse(init.body).title : undefined
    if (init.method === 'POST' || init.method === 'PATCH') {
      if (typeof title !== 'string' || !validTitle(title)) return error(422, 'VALIDATION_ERROR')
    }
    if (!id && init.method === 'POST') {
      const chat: Chat = { chat_id: crypto.randomUUID(), title, created_at: now, updated_at: now,
        project_id: null, active_request_id: null, can_write: true }
      messages.set(chat.chat_id, [])
      rows.unshift(chat)
      return Response.json(chat, { status: 201 })
    }
    const index = rows.findIndex(row => row.chat_id === id)
    const chat = rows[index]
    if (!chat) return error(404, 'NOT_FOUND')
    if (init.method === 'GET') return Response.json(chat)
    if (chat.project_id !== null) return error(403, 'FORBIDDEN')
    if (init.method === 'PATCH') {
      rows.splice(index, 1)
      rows.unshift({ ...chat, title, updated_at: now })
      return Response.json(rows[0])
    }
    if (init.method === 'DELETE') {
      rows.splice(index, 1)
      messages.delete(id)
      return Response.json({ id, deleted_at: now, purge_after: null })
    }
    throw new TypeError('Нет локального обработчика')
  }
}
