import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { renderToStaticMarkup } from 'react-dom/server'
import { expect, test } from 'vitest'
import type { FileInfo } from '../../src/features/files/api/filesApi'
import { AttachmentList } from '../../src/features/files/components/AttachmentList'
import type { Attachment } from '../../src/features/files/model/attachmentDrafts'

function renderDraft(items: Attachment[], chat = '') {
  const client = new QueryClient()
  return renderToStaticMarkup(
    <QueryClientProvider client={client}>
      <AttachmentList user="demo_user" chat={chat} items={items} disabled={false}
        remove={() => {}} retry={() => {}} />
    </QueryClientProvider>,
  )
}

test('exposes local Markdown preview in an unsent draft even after an upload error', () => {
  const html = renderDraft([
    { key: 'markdown', file: new File(['# Заголовок'], 'draft.md'), error: 'Ошибка загрузки' },
    { key: 'text', file: new File(['текст'], 'draft.txt') },
  ])
  expect(html).toContain('aria-label="Открыть draft.md"')
  expect(html).toContain('aria-label="Повторить загрузку draft.md"')
  expect(html).not.toContain('aria-label="Открыть draft.txt"')
})

test('keeps preview available for uploaded Markdown and separates file size and processing statuses', () => {
  const info: FileInfo = {
    file_id: 'draft-file', filename: 'uploaded.md', size_bytes: 420, media_type: 'text/markdown',
    scope: { kind: 'personal', chat_id: 'draft-chat' },
    text_status: 'processing', text_stage: 'extracting', index_status: 'queued',
  }
  const html = renderDraft([{ key: 'uploaded', info }], 'draft-chat')
  expect(html).toContain('aria-label="Открыть uploaded.md"')
  expect(html).toContain('<small>420 Б</small>')
  expect(html).toContain('<small>Извлечение текста</small><small>Индекс в очереди</small>')
  expect(html).not.toContain(' · ')
})
