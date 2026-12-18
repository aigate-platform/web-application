import type { FileInfo, Settings } from '../api/filesApi'
import { ApiError } from '../../../api/errors'

export function extension(name: string) {
  return name.includes('.') ? name.slice(name.lastIndexOf('.') + 1).toLowerCase() : ''
}

export function formatSize(bytes: number) {
  const [scale, unit] = bytes >= 1_000_000_000 ? [1_000_000_000, 'ГБ'] :
    bytes >= 1_000_000 ? [1_000_000, 'МБ'] :
    bytes >= 1_000 ? [1_000, 'КБ'] : [1, 'Б']
  return (bytes / scale).toLocaleString('ru-RU', { maximumFractionDigits: 1 }) + ' ' + unit
}

export function validateOriginal(file: File, settings: Settings) {
  if (!settings.supported_extensions.some(ext => ext === extension(file.name)))
    return 'Формат не поддерживается — ' + file.name
  const maxBytes = settings.file_limits.max_file_bytes
  if (file.size > maxBytes) return 'Максимальный размер файла — ' + formatSize(maxBytes)
}

export function validate(files: File[], count: number, settings: Settings) {
  const { max_attachments, max_user_bytes } = settings.file_limits
  if (count + files.length > max_attachments) return 'Максимум вложений — ' + max_attachments
  for (const file of files) {
    const error = validateOriginal(file, settings)
    if (error) return error
  }
  if (files.reduce((sum, f) => sum + f.size, 0) > max_user_bytes) return 'Превышена квота хранения'
}

export function inScope(info: FileInfo, chat: string, project?: string | null, uploadedHere = false) {
  const scope = info.scope
  return project ? scope.kind === 'project' && scope.project_id === project :
    scope.kind === 'personal' && (scope.chat_id === chat || (uploadedHere && !scope.chat_id))
}

export function uploadError(error: unknown) {
  if (!(error instanceof ApiError) || !error.status || error.status >= 500 || error.status === 408)
    return 'Загрузка не подтверждена. Повтор может создать копию.'
  const code = error.dto?.code
  if (error.status === 413) return 'Превышен размер файла или запроса'
  if (error.status === 415 || code === 'UNSUPPORTED_FILE') return 'Файл не поддерживается или защищён паролем'
  if (code === 'FILE_QUOTA_EXCEEDED') return 'Недостаточно места в библиотеке'
  if (code === 'ATTACHMENT_LIMIT') return 'Превышено число вложений'
  return error.dto?.message || 'Не удалось загрузить файл'
}

export function processing(info: FileInfo) {
  const text = info.text_status === 'processing' ?
    info.text_stage === 'ocr' ? 'Распознавание текста (OCR)' : 'Извлечение текста' :
    info.text_status === 'queued' ? 'Ожидает обработки' :
    info.text_status === 'failed' ? info.error_message || 'Ошибка обработки' :
    info.text_status === 'ready' ? 'Текст готов' : 'Оригинал загружен'
  const index = { not_started: '', queued: 'Индекс в очереди', processing: 'Индексация',
    indexed: 'Проиндексирован', failed: 'Ошибка индексации' }[info.index_status]
  return [text, index].filter(Boolean).join(' · ')
}

export function needsRefresh(info: FileInfo, tracking: boolean) {
  return (tracking && info.text_status === 'uploaded') ||
    ['queued', 'processing'].includes(info.text_status) ||
    ['queued', 'processing'].includes(info.index_status)
}
