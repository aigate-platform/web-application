import type { Chat } from '../../features/chats/api/chatsApi'
import type { FileInfo, Settings, Project } from '../../features/files/api/filesApi'
import { extension, inScope } from '../../features/files/lib/files'

export const mockFileSettings: Settings = {
  supported_extensions: ['txt', 'md', 'csv', 'docx', 'xlsx', 'pdf', 'png', 'jpg', 'jpeg'],
  file_limits: { max_attachments: 10, max_file_bytes: 10_000_000, max_user_bytes: 20_000_000_000 },
}
const error = (status: number, code: string) =>
  Response.json({ code, message: 'Синтетический ответ', trace_id: 'mock-files' }, { status })

export function filesMock(rows: Chat[], user: string, settings: Settings = mockFileSettings) {
  const files = new Map<string, { info: FileInfo, original: File, started?: number }>()
  const projects: Project[] = user === 'demo_mod' ? [] : ['Редакция', 'Исследования', 'Архив'].map((title, i) => ({
    title, project_id: i ? 'project-' + i : 'project', my_role: i === 0 ? 'owner' : i === 1 ? 'editor' : 'viewer',
    owner_id: i ? 'demo-owner' : user, created_at: new Date().toISOString(),
  }))
  for (const project of projects) {
    const original = new File(['Материалы проекта'], project.title + '.md')
    const info: FileInfo = { file_id: crypto.randomUUID(), filename: original.name, size_bytes: original.size,
      media_type: 'text/markdown', scope: { kind: 'project', project_id: project.project_id },
      text_status: 'ready', index_status: 'indexed' }
    files.set(info.file_id, { info, original })
  }
  const attempted = new Set<string>()
  const visible = (info: FileInfo) => info.scope.kind === 'project'
    ? projects.some(p => p.project_id === info.scope.project_id) : rows.some(c => c.chat_id === info.scope.chat_id)

  function begin(chat: Chat, ids: string[]) {
    if (ids.length > settings.file_limits.max_attachments) return error(422, 'ATTACHMENT_LIMIT')
    if (new Set(ids).size !== ids.length) return error(422, 'VALIDATION_ERROR')
    const selected = ids.map(id => files.get(id))
    for (const file of selected) {
      if (!file || !visible(file.info) || !inScope(file.info, chat.chat_id, chat.project_id))
        return error(422, 'UNSUPPORTED_FILE')
    }
    for (const file of selected) if (file) file.started ??= Date.now()
  }
  function failed(ids: string[]) {
    return ids.some(id => files.get(id)?.info.filename === 'ocr-error.pdf')
  }
  function current({ info, started }: { info: FileInfo, started?: number }): FileInfo {
    if (started === undefined) return info
    const elapsed = Date.now() - started
    if (elapsed < 3500) return { ...info, text_status: 'processing',
      text_stage: ['pdf', 'jpg', 'jpeg', 'png'].includes(extension(info.filename)) ? 'ocr' : 'extracting' }
    return failed([info.file_id]) ?
      { ...info, text_status: 'failed', error_code: 'FILE_EXTRACTION_FAILED' } :
      { ...info, text_status: 'ready', index_status: elapsed < 9500 ? 'processing' : 'indexed' }
  }
  async function handle(url: URL, init: RequestInit) {
    if (url.pathname === '/api/v1/projects') return Response.json({ items: projects })
    if (url.pathname === '/api/v1/settings/client') return Response.json(settings)
    const [, , , , rawId, action] = url.pathname.split('/')
    if (init.method === 'POST' && !rawId) {
      const body = init.body
      if (!(body instanceof FormData)) return error(415, 'UNSUPPORTED_FILE')
      const original = body.get('file')
      const metadata = body.get('metadata')
      if (!(original instanceof File) || !(metadata instanceof Blob) || metadata.type !== 'application/json')
        return error(422, 'VALIDATION_ERROR')
      const { chat_id } = JSON.parse(await metadata.text())
      const chat = rows.find(row => row.chat_id === chat_id)
      if (!chat) return error(404, 'NOT_FOUND')
      if (!chat.can_write) return error(403, 'FORBIDDEN')
      const filename = original.name
      if (filename === 'network.txt' && !attempted.has(chat_id)) {
        attempted.add(chat_id)
        throw new TypeError('Синтетический сбой загрузки')
      }
      if (filename === 'protected.pdf' || !settings.supported_extensions.some(ext => ext === extension(filename)))
        return error(422, 'UNSUPPORTED_FILE')
      if (original.size > settings.file_limits.max_file_bytes) return error(413, 'FILE_TOO_LARGE')
      const total = [...files.values()].reduce((sum, f) => sum + f.info.size_bytes, original.size)
      if (filename === 'quota.txt' || total > settings.file_limits.max_user_bytes)
        return error(422, 'FILE_QUOTA_EXCEEDED')
      if (filename === 'slow.txt') await new Promise(resolve => setTimeout(resolve, 2500))
      init.signal?.throwIfAborted()
      const info: FileInfo = {
        file_id: crypto.randomUUID(), filename, size_bytes: original.size,
        media_type: original.type || 'application/octet-stream',
        scope: chat.project_id ? { kind: 'project', chat_id, project_id: chat.project_id } : { kind: 'personal', chat_id },
        text_status: 'uploaded', index_status: 'not_started',
      }
      files.set(info.file_id, { info, original })
      return Response.json(info, { status: 201 })
    }
    if (!rawId) {
      const chat = url.searchParams.get('chat_id')
      const project = url.searchParams.get('project_id')
      if (chat && project) return error(422, 'VALIDATION_ERROR')
      if (project && !projects.some(p => p.project_id === project)) return error(403, 'FORBIDDEN')
      const all = [...files.values()].map(current).filter(info => visible(info) &&
        (chat ? info.scope.chat_id === chat : project ? info.scope.project_id === project : info.scope.kind === 'personal'))
      const start = Number(url.searchParams.get('cursor'))
      const end = start + Number(url.searchParams.get('limit') ?? 5)
      return Response.json({ items: all.slice(start, end), next_cursor: end < all.length ? String(end) : undefined })
    }
    const file = files.get(decodeURIComponent(rawId))
    if (!file || !visible(file.info)) return error(404, 'NOT_FOUND')
    const { info, original } = file
    if (init.method === 'DELETE') {
      if (info.scope.kind === 'project' && projects.find(p => p.project_id === info.scope.project_id)?.my_role === 'viewer')
        return error(403, 'FORBIDDEN')
      files.delete(info.file_id)
      return new Response(null, { status: 204 })
    }
    const ext = extension(info.filename)
    if (action === 'download') return new Response(original, { headers: { 'Content-Type': 'application/octet-stream' } })
    if (action === 'preview') return ['txt', 'md'].includes(ext)
      ? new Response(await original.text(), { headers: { 'Content-Type': 'text/plain' } }) : error(422, 'UNSUPPORTED_FILE')
    return Response.json(current(file))
  }
  return { handle, begin, failed }
}
