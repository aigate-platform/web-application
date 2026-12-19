import type { FileInfo } from '../../features/files/api/filesApi'
import { extension } from '../../features/files/lib/files'
import { mockFileSettings } from './filesMock'

const error = (status: number, code: string) =>
  Response.json({ code, message: 'Синтетический ответ', trace_id: 'mock-knowledge' }, { status })

export function createKnowledgeMock(settings = mockFileSettings) {
  let sequence = 0
  const documents = new Map<string, { position: number, original: File, info: FileInfo, start?: number }>()

  function add(original: File, start?: number) {
    const info: FileInfo = {
      file_id: crypto.randomUUID(), filename: original.name, size_bytes: original.size,
      media_type: original.type || 'application/octet-stream', scope: { kind: 'knowledge' },
      text_status: start === undefined ? 'ready' : 'queued',
      index_status: start === undefined ? 'indexed' : 'not_started',
    }
    documents.set(info.file_id, { position: ++sequence, original, info, start })
    return info
  }

  for (let n = 23; n > 0; n--) {
    add(new File(['Синтетический документ базы знаний'], `Справка ${n}.txt`, { type: 'text/plain' }))
  }

  function current({ info, start }: { info: FileInfo, start?: number }): FileInfo {
    if (start === undefined) return info
    const elapsed = Date.now() - start
    if (elapsed < 1000) return info
    if (elapsed < 4000) return { ...info, text_status: 'processing',
      text_stage: ['pdf', 'png', 'jpg', 'jpeg'].includes(extension(info.filename)) ? 'ocr' : 'extracting' }
    if (info.filename === 'ocr-error.pdf') return { ...info, text_status: 'failed',
      error_code: 'FILE_EXTRACTION_FAILED', error_message: 'Не удалось извлечь текст' }
    if (elapsed < 8000) return { ...info, text_status: 'ready', index_status: 'processing' }
    if (info.filename === 'index-error.txt') return { ...info, text_status: 'ready', index_status: 'failed',
      error_code: 'INDEXING_FAILED', error_message: 'Не удалось построить индекс' }
    return { ...info, text_status: 'ready', index_status: 'indexed' }
  }

  return (url: URL, init: RequestInit, isAdmin: boolean) => {
    const adminPath = url.pathname.startsWith('/api/v1/admin/')
    if (adminPath && !isAdmin) return error(403, 'FORBIDDEN')
    const [, , , root, part, suffix] = url.pathname.split('/')
    const rawId = adminPath ? suffix : part
    if (adminPath && !rawId && init.method === 'POST') {
      const original = init.body instanceof FormData ? init.body.get('file') : null
      if (!(original instanceof File)) return error(422, 'VALIDATION_ERROR')
      if (!settings.supported_extensions.some(ext => ext === extension(original.name)) ||
        original.name === 'protected.pdf') return error(415, 'UNSUPPORTED_FILE')
      if (original.size > settings.file_limits.max_file_bytes) return error(413, 'FILE_TOO_LARGE')
      return Response.json(add(original, Date.now()), { status: 201 })
    }
    if (root === 'knowledge' && !rawId && init.method === 'GET') {
      const cursor = Number(url.searchParams.get('cursor') ?? sequence + 1)
      const limit = Number(url.searchParams.get('limit') ?? 20)
      if (!Number.isSafeInteger(cursor) || cursor < 1 || !Number.isInteger(limit) || limit < 1 || limit > 100)
        return error(400, 'VALIDATION_ERROR')
      const rows = [...documents.values()].reverse().filter(row => row.position < cursor)
      const page = rows.slice(0, limit)
      const last = page.at(-1)
      return Response.json({
        items: page.map(current),
        next_cursor: last && rows.length > limit ? String(last.position) : undefined,
      })
    }
    if (rawId) {
      const id = decodeURIComponent(rawId)
      const document = documents.get(id)
      if (!document) return error(404, 'NOT_FOUND')
      if (adminPath && init.method === 'DELETE') {
        documents.delete(id)
        return new Response(null, { status: 204 })
      }
      if (!adminPath && init.method === 'GET') {
        return suffix === 'download' ? new Response(document.original, {
          headers: { 'Content-Type': 'application/octet-stream' },
        }) : Response.json(current(document))
      }
    }
    throw new TypeError('Нет локального обработчика базы знаний')
  }
}
