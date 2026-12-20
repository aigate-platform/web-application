import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { createMock } from '../../src/app/dev/authMock'
import { ServiceConversation } from '../../src/features/chats/components/ServiceConversation'
import { ServiceChatView } from '../../src/features/chats/components/ServiceChatView'
import { orderedMessages } from '../../src/features/chats/lib/messageHistory'
import {
  downloadIncidentFile, getIncident, getIncidentChat, getIncidentFiles, getIncidentMessages, previewIncidentFile,
} from '../../src/features/incidents/api/incidentsApi'

const origin = 'https://ui.test'
let transport: ReturnType<typeof createMock>

beforeEach(() => {
  transport = createMock()
  vi.stubGlobal('location', { origin })
  vi.stubGlobal('fetch', transport)
})
afterEach(() => vi.unstubAllGlobals())

async function login(account: string) {
  const result = await transport(new URL('/api/v1/auth/login', origin), {
    method: 'POST', body: JSON.stringify({ login: account, password: 'Demo-Access-2026' }),
  })
  expect(result.status).toBe(200)
}

test.each(['demo_admin', 'demo_mod'])('reads a long incident chat and its file through service operations for %s', async account => {
  await login(account)
  const id = 'demo-incident-2'
  const detail = await getIncident(id)
  const chat = await getIncidentChat(id)
  expect(chat.chat_id).toBe(detail.incident.chat_id)
  const pages = []
  let cursor: string | undefined
  for (const size of [20, 20, 20, 4]) {
    const page = await getIncidentMessages(id, cursor)
    expect(page.items).toHaveLength(size)
    expect(page.items.every(item => item.chat_id === chat.chat_id)).toBe(true)
    pages.push(page)
    cursor = page.next_cursor
  }
  expect(cursor).toBeUndefined()
  const highlightId = detail.original_message?.message_id
  expect(highlightId).toBeTruthy()
  expect(pages[0]?.items.some(item => item.message_id === highlightId)).toBe(false)
  const messages = orderedMessages(pages)
  expect(messages).toHaveLength(64)
  expect(chat.owner_id).toBe(detail.incident.user_id)
  expect(detail.original_message?.author).toMatchObject({
    user_id: chat.owner_id, display_name: 'Демо-пользователь 2',
  })
  expect(messages.find(item => item.message_id === highlightId)).toEqual(detail.original_message)
  for (const item of messages.filter(item => item.role === 'user')) {
    expect(item.author).toEqual(detail.original_message?.author)
  }
  const html = renderToStaticMarkup(<MemoryRouter>
    <ServiceChatView user={detail.incident.user_id} chat={chat} messages={messages} highlightId={highlightId}
      back={{ to: `/security/incidents/${id}`, label: 'К инциденту' }} pending={false} />
  </MemoryRouter>)
  expect(html).toContain(`href="/security/incidents/${id}"`)
  expect(html).not.toContain('Связанные файлы')
  expect(html).not.toContain('Обработанный контекст')
  expect(html).toContain(' Только чтение</span>')
  expect(html).toContain('<dt>Проект</dt><dd>Исследовательский проект</dd>')
  expect(html).toContain('Демо-пользователь 2')
  expect(html).not.toContain('>Демо-пользователь<')
  expect(html).not.toContain('>Вы<')
  expect(html.match(/Сообщение связано с инцидентом/g)).toHaveLength(1)
  expect(html).toContain('<strong>Ответ')
  expect(html).toContain('Некоторые данные не удалось восстановить')
  expect(html).not.toContain('textarea')
  expect(renderToStaticMarkup(<ServiceConversation user={account} messages={messages} highlightId="missing" />))
    .not.toContain('Сообщение связано с инцидентом')
  const { items } = await getIncidentFiles(id)
  const file = items[0]
  expect.assert(file)
  await expect(previewIncidentFile(id, file.file_id)).resolves.toContain('Демонстрационное вложение')
  await expect(downloadIncidentFile(id, file.file_id)).resolves.toBeInstanceOf(Blob)
  await expect(previewIncidentFile(id, 'unrelated')).rejects.toMatchObject({ status: 404 })
})

test('handles empty, soft-deleted, missing and expired chats and forbids ordinary users', async () => {
  await login('demo_mod')
  await expect(getIncidentChat('demo-incident-2')).resolves.toMatchObject({
    deleted_at: '2026-12-19T17:00:00Z', purge_after: '2027-01-18T17:00:00Z',
  })
  await expect(getIncidentMessages('demo-incident-3')).resolves.toEqual({ items: [] })
  await expect(getIncidentChat('missing')).rejects.toMatchObject({ status: 404 })
  await expect(getIncidentMessages('demo-incident-4')).rejects.toMatchObject({ status: 410 })
  await login('demo_user')
  await expect(getIncidentChat('demo-incident-1')).rejects.toMatchObject({ status: 403 })
  await expect(getIncidentMessages('demo-incident-1')).rejects.toMatchObject({ status: 403 })
  await expect(getIncidentFiles('demo-incident-1')).rejects.toMatchObject({ status: 403 })
})
