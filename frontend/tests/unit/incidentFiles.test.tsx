import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { createMock } from '../../src/app/dev/authMock'
import { mockIncidentMaterial } from '../../src/app/dev/incidentsMock'
import { downloadIncidentFile, getIncidentFiles, previewIncidentFile } from '../../src/features/incidents/api/incidentsApi'
import { IncidentFilesPage } from '../../src/features/incidents/components/IncidentFilesPage'

const { useQuery } = vi.hoisted(() => ({ useQuery: vi.fn() }))
vi.mock('@tanstack/react-query', () => ({ useQuery, useQueryClient: () => ({}) }))

const origin = 'https://ui.test'
const incident = 'demo-incident-1'
let transport: ReturnType<typeof createMock>

beforeEach(() => {
  transport = createMock()
  vi.stubGlobal('location', { origin })
  vi.stubGlobal('fetch', transport)
  useQuery.mockReset()
})
afterEach(() => vi.unstubAllGlobals())

async function login(account: string) {
  const result = await transport(new URL('/api/v1/auth/login', origin), {
    method: 'POST', body: JSON.stringify({ login: account, password: 'Demo-Access-2026' }),
  })
  expect(result.status).toBe(200)
}

function renderFiles() {
  return renderToStaticMarkup(<MemoryRouter><IncidentFilesPage user="demo_mod" id={incident} /></MemoryRouter>)
}

test.each(['demo_admin', 'demo_mod'])('lists pages and reads only linked files for %s', async account => {
  await login(account)
  const first = await getIncidentFiles(incident, { limit: 10 })
  expect(first.items).toHaveLength(10)
  expect(first.next_cursor).toBeTruthy()
  const last = await getIncidentFiles(incident, { limit: 10, cursor: first.next_cursor })
  expect(last.items).toHaveLength(3)
  expect(last.next_cursor).toBeUndefined()
  expect(new Set([...first.items, ...last.items].map(file => file.file_id)).size).toBe(13)
  const [markdown, text, pdf, , invalidText] = first.items
  expect.assert(markdown && text && pdf && invalidText)
  await expect(previewIncidentFile(incident, markdown.file_id)).resolves.toContain('# Демонстрационное вложение')
  await expect(previewIncidentFile(incident, text.file_id)).resolves.toContain('Строка для предпросмотра.')
  await expect(downloadIncidentFile(incident, pdf.file_id)).resolves.toBeInstanceOf(Blob)
  await expect(previewIncidentFile(incident, pdf.file_id)).rejects.toMatchObject({ status: 422 })
  await expect(previewIncidentFile(incident, invalidText.file_id)).rejects.toMatchObject({ status: 422 })
  await expect(downloadIncidentFile('demo-incident-2', markdown.file_id)).rejects.toMatchObject({ status: 404 })
})

test('handles empty, forbidden, missing and expired file lists', async () => {
  await login('demo_user')
  await expect(getIncidentFiles(incident)).rejects.toMatchObject({ status: 403 })
  await login('demo_mod')
  await expect(getIncidentFiles('demo-incident-3')).resolves.toEqual({ items: [] })
  await expect(getIncidentFiles('missing')).rejects.toMatchObject({ status: 404 })
  await expect(getIncidentFiles('demo-incident-4')).rejects.toMatchObject({ status: 410 })
})

test('renders file metadata and only read actions with cursor navigation', async () => {
  const data = await mockIncidentMaterial(incident, 'files', new URLSearchParams({ limit: '10' })).json()
  useQuery.mockReturnValue({ data })
  const html = renderFiles()
  expect(html).toContain('href="/security/incidents/demo-incident-1"')
  expect(html).toContain('Извлечение текста')
  expect(html).toContain('Индексация')
  expect(html).toContain('OCR')
  expect(html).toContain('title="Не удалось извлечь текст из файла">Ошибка</span>')
  expect(html).not.toContain('FILE_EXTRACTION_FAILED')
  expect(html).toContain('aria-label="Открыть Служебный материал.md"')
  expect(html).not.toContain('aria-label="Открыть Демонстрационный файл 3.pdf"')
  expect(html).toContain('aria-label="Скачать Демонстрационный файл 3.pdf"')
  expect(html).toContain('Страницы файлов инцидента')
  expect(html).not.toMatch(/Загрузить|Удалить|Выбрать/)
})

test('uses the safe error description as the status tooltip', async () => {
  const data = await mockIncidentMaterial(incident, 'files', new URLSearchParams({ limit: '10' })).json()
  const failed = data.items.find((file: { text_status: string }) => file.text_status === 'failed')
  expect.assert(failed)
  failed.error_message = 'В документе отсутствует доступный текст.'
  useQuery.mockReturnValue({ data: { items: [failed] } })
  expect(renderFiles()).toContain('title="В документе отсутствует доступный текст.">Ошибка</span>')
  expect(renderFiles()).not.toContain('FILE_EXTRACTION_FAILED')
})

test.each([403, 404, 410])('hides cached rows and pagination on HTTP %s', async status => {
  const data = await mockIncidentMaterial(incident, 'files', new URLSearchParams({ limit: '10' })).json()
  useQuery.mockReturnValue({ isError: true, error: new ApiError('http', status), data })
  const html = renderFiles()
  expect(html).toContain(status === 410 ? 'Срок доступа к файлам истёк' : 'Файлы недоступны')
  expect(html).not.toContain('<table')
  expect(html).not.toContain('Страницы файлов инцидента')
})
