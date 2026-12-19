import type { FileInfo } from '../../features/files/api/filesApi'

const markdown = '# Демонстрационное вложение\n\nСвязано со служебным чатом.'
export const incidentAttachmentId = (chatId: string) => `demo-incident-file-${chatId}`

export function serviceChatFiles(chatId: string, projectId: string | null, attachmentId: string) {
  const scope: FileInfo['scope'] = projectId ? { kind: 'project', chat_id: chatId, project_id: projectId } :
    { kind: 'personal', chat_id: chatId }
  const first: FileInfo = {
    file_id: attachmentId, filename: 'Служебный материал.md', size_bytes: new TextEncoder().encode(markdown).length,
    media_type: 'text/markdown', scope, text_status: 'ready', index_status: 'not_started',
  }
  const rest = Array.from({ length: 12 }, (_, index) => {
    const text = `Синтетическое содержимое файла ${index + 2}.\nСтрока для предпросмотра.`
    const format = index % 4
    const info: FileInfo = {
      file_id: `demo-file-${chatId}-${index + 2}`,
      filename: `Демонстрационный файл ${index + 2}.${['txt', 'pdf', 'md', 'txt'][format]}`,
      size_bytes: new TextEncoder().encode(text).length,
      media_type: ['text/plain', 'application/pdf', 'text/markdown', 'application/octet-stream'][format] ?? 'text/plain',
      scope, text_status: 'ready', index_status: format === 0 ? 'indexed' : 'not_started',
    }
    if (format === 1) return { info: { ...info, text_status: 'processing', text_stage: 'ocr' } satisfies FileInfo, text }
    if (format === 3) return {
      info: { ...info, text_status: 'failed', error_code: 'FILE_EXTRACTION_FAILED' } satisfies FileInfo, text,
    }
    return { info, text }
  })
  return [{ info: first, text: markdown }, ...rest]
}
