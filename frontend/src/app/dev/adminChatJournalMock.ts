import type { components } from '../../api/generated/schema'
import type { AdminChat } from '../../features/adminChats/api/adminChatsApi'
import { serviceChatFiles } from './serviceChatFiles.fixtures'
import { serviceContextRecords } from './serviceContext.fixtures'

type Account = components['schemas']['Account']
type Message = components['schemas']['Message']
const noStore = { 'Cache-Control': 'no-store' }
const historySize = (id: string) => id === 'demo-admin-chat-26' ? 0 : 44

const error = (status: number, code: string) => Response.json({
  code, message: 'Синтетический ответ', trace_id: 'mock-admin-chats',
}, { status, headers: noStore })

function page<T>(items: T[], query: URLSearchParams, chronological = false) {
  const start = Number(query.get('cursor') ?? 0)
  const limit = Number(query.get('limit') ?? 20)
  if (!Number.isInteger(start) || start < 0 || start > items.length ||
    !Number.isInteger(limit) || limit < 1 || limit > 100) return error(400, 'VALIDATION_ERROR')
  const end = start + limit
  const slice = items.slice(start, end)
  return Response.json({ items: chronological ? slice.reverse() : slice, next_cursor: end < items.length ? String(end) : undefined },
    { headers: noStore })
}

export function createAdminChatJournalMock(accounts: () => Account[]) {
  const former: Account = {
    user_id: 'demo_former', login: 'demo_former', display_name: 'Ирина Волкова', status: 'deleted', role: 'user',
    is_primary_admin: false, blocked_at: null, must_change_password: false, created_at: '2026-01-01T00:00:00Z',
  }
  const owners = ['demo_user', 'demo_mod', former.user_id, 'demo_unknown']
  const chats = Array.from({ length: 26 }, (_, index): AdminChat => {
    const deleted = index % 4 === 2
    // These projects are outside the administrator's personal project directory.
    const project_id = index === 25 ? 'demo-project-archived' :
      index % 3 === 0 ? null : `demo-project-${index % 2 + 1}`
    return {
      chat_id: `demo-admin-chat-${index + 1}`,
      title: `Демонстрационная переписка ${index + 1}`,
      owner_id: owners[index % owners.length] ?? 'demo_user',
      project_id,
      project_name: project_id === 'demo-project-1' ? 'Исследовательский проект' : null,
      deleted_at: deleted ? '2026-12-19T15:00:00Z' : null,
      deleted_by: deleted ? 'demo_admin' : null,
      purge_after: deleted ? '2027-01-18T15:00:00Z' : null,
    }
  })
  const filesByChat = new Map(chats.map(chat => [chat.chat_id, chat.chat_id === 'demo-admin-chat-26' ? [] :
    serviceChatFiles(chat.chat_id, chat.project_id, 'demo-admin-file-' + chat.chat_id)]))
  const filesById = new Map([...filesByChat.values()].flat().map(file => [file.info.file_id, file]))
  const projects = new Map<string, string | null>()
  for (const chat of chats) {
    if (chat.project_id) projects.set(chat.project_id, chat.project_name)
  }

  return (url: URL) => {
    const query = url.searchParams
    const search = query.get('q')?.toLocaleLowerCase('ru') ?? ''
    if (url.pathname === '/api/v1/admin/chats/filter-options') {
      const options: components['schemas']['AdminChatFilterOptions'] = {
        projects: Array.from(projects, ([project_id, project_name]) => ({ project_id, project_name })),
      }
      return Response.json(options, { headers: noStore })
    }
    if (url.pathname === '/api/v1/admin/chats') {
      const owner = query.get('user_id')
      const project = query.get('project_id')
      const deleted = query.get('deleted')
      if (deleted !== null && deleted !== 'true' && deleted !== 'false') return error(400, 'VALIDATION_ERROR')
      return page(chats.filter(chat => (!owner || chat.owner_id === owner) && (!project || chat.project_id === project) &&
        (deleted === null || (chat.deleted_at !== null) === (deleted === 'true')) &&
        chat.title.toLocaleLowerCase('ru').includes(search)), query)
    }
    const fileRoute = /^\/api\/v1\/admin\/files\/([^/]+)\/(download|preview)$/.exec(url.pathname)
    if (fileRoute?.[1]) {
      const id = decodeURIComponent(fileRoute[1])
      if (id === 'demo-admin-file-expired') return error(410, 'GONE')
      const item = filesById.get(id)
      if (!item) return error(404, 'NOT_FOUND')
      const preview = fileRoute[2] === 'preview'
      if (preview && !['text/plain', 'text/markdown'].includes(item.info.media_type)) return error(422, 'UNSUPPORTED_FILE_TYPE')
      return new Response(item.text, { headers: {
        ...noStore, 'Content-Type': preview ? 'text/plain' : 'application/octet-stream',
      } })
    }
    const requestRoute = /^\/api\/v1\/admin\/requests\/([^/]+)\/context$/.exec(url.pathname)
    if (requestRoute?.[1]) {
      const requestId = decodeURIComponent(requestRoute[1])
      const match = /^(demo-admin-chat-[\w-]+)-request-(0|[1-9]\d*)$/.exec(requestId)
      const chatId = match?.[1]
      const index = Number(match?.[2])
      if (chatId === 'demo-admin-chat-expired') return error(410, 'GONE')
      if (!chatId || !chats.some(chat => chat.chat_id === chatId) || index >= historySize(chatId) / 2) {
        return error(404, 'NOT_FOUND')
      }
      if (index === 20) return error(410, 'GONE')
      const count = index === 21 ? 23 : index === 19 ? 0 : 1
      return page(serviceContextRecords({ requestId, checkPrefix: requestId,
        createdAt: new Date(Date.UTC(2026, 11, 18, 12, index * 2)).toISOString(),
        modelId: 'demo-model-1', count }), query)
    }
    const users = [...accounts(), former]
    const chatRoute = /^\/api\/v1\/admin\/chats\/([^/]+)(?:\/(messages|files))?$/.exec(url.pathname)
    if (chatRoute?.[1]) {
      const id = decodeURIComponent(chatRoute[1])
      if (id === 'demo-admin-chat-expired') return error(410, 'GONE')
      const chat = chats.find(item => item.chat_id === id)
      if (!chat) return error(404, 'NOT_FOUND')
      if (!chatRoute[2]) return Response.json(chat, { headers: noStore })
      if (chatRoute[2] === 'files') return page((filesByChat.get(id) ?? []).map(item => item.info), query)
      const owner = users.find(account => account.user_id === chat.owner_id)
      const count = historySize(id)
      const history = Array.from({ length: count }, (_, index): Message => {
        const step = count - index - 1
        const user = step % 2 === 0
        return {
          message_id: `${id}-message-${step}`, chat_id: id, request_id: `${id}-request-${Math.floor(step / 2)}`,
          role: user ? 'user' : 'assistant',
          text: user ? `Демонстрационное сообщение ${step + 1}.` : `**Ответ ${step + 1}.**\n\n- Детали обсуждения`,
          author: user ? { user_id: chat.owner_id, display_name: owner?.display_name ?? '', deleted: owner?.status === 'deleted' } : null,
          model_id: user ? null : 'demo-model-1',
          created_at: new Date(Date.UTC(2026, 11, 18, 12, step)).toISOString(),
          file_ids: [], sources: [], warnings: [],
        }
      })
      return page(history, query, true)
    }
    if (url.pathname === '/api/v1/admin/users') {
      const role = query.get('role')
      const status = query.get('status')
      return page(users.filter(account => (!role || account.role === role) && (!status || account.status === status) &&
        [account.display_name, account.login].some(value => value.toLocaleLowerCase('ru').includes(search))), query)
    }
    const id = decodeURIComponent(url.pathname.slice('/api/v1/admin/users/'.length))
    const owner = users.find(account => account.user_id === id)
    return owner ? Response.json(owner, { headers: noStore }) : error(404, 'NOT_FOUND')
  }
}
