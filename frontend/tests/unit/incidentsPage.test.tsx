import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter, Route, Routes, useParams } from 'react-router'
import { expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { getMockIncident, listMockIncidents } from '../../src/app/dev/incidentsMock'
import { IncidentDetailPage } from '../../src/features/incidents/components/IncidentDetailPage'
import { IncidentsPage } from '../../src/features/incidents/components/IncidentsPage'
import type { IncidentDetail } from '../../src/features/incidents/api/incidentsApi'

const { useQuery } = vi.hoisted(() => ({ useQuery: vi.fn() }))
vi.mock('@tanstack/react-query', () => ({
  useQuery: ({ queryKey }: { queryKey: string[] }) => queryKey[0] === 'incidentFilterOptions' ? {} : useQuery(),
}))

function renderJournal() {
  return renderToStaticMarkup(<MemoryRouter><IncidentsPage user="demo_mod" /></MemoryRouter>)
}

test.each([
  [new ApiError('http', 403), 'Раздел недоступен'],
  [new ApiError('http', 404), 'Раздел недоступен'],
  [new ApiError('http', 500), 'Не удалось получить инциденты'],
  [new ApiError('timeout'), 'Не удалось получить инциденты'],
])('hides the journal when a query with cached data fails (%s)', async (error, title) => {
  const data = await listMockIncidents(new URL('https://ui.test/api/v1/security/incidents')).json()
  useQuery.mockReturnValue({
    isError: true, error, data, refetch: vi.fn(),
  })
  const html = renderJournal()
  expect(html).toContain(title)
  expect(html).toContain('Повторить')
  expect(html).not.toContain('Период (UTC)')
  expect(html).not.toContain('Тип события')
  expect(html).not.toContain('<table')
  expect(html).not.toContain('demo-incident-1')
  expect(html).not.toContain('Страницы журнала инцидентов')
})

test('keeps filters visible after a successful query with no matching incidents', () => {
  useQuery.mockReturnValue({ isSuccess: true, data: { items: [] } })
  const html = renderJournal()
  expect(html).toContain('Период (UTC)')
  expect(html).toContain('Тип события')
  for (const label of ['Пользователь', 'Модель', 'Правило DLP']) expect(html).toContain(`aria-label="${label}"`)
  expect(html).toMatch(/<button[^>]+disabled=""[^>]*><span>Сбросить/)
  expect(html).toContain('Инциденты не найдены')
  expect(html).not.toContain('Повторить')
})

test('renders names in the journal and falls back to IDs or an em dash', async () => {
  const data = await listMockIncidents(new URL('https://ui.test/api/v1/security/incidents?limit=4')).json()
  useQuery.mockReturnValue({ isSuccess: true, data })
  const html = renderJournal()
  for (const label of ['Демо-пользователь 1', 'Демо-модель 1', 'demo-user-4', 'demo-model-long-identifier-']) {
    expect(html).toContain(label)
  }
  expect(html).toMatch(/>—<\/td>/)
})

test('keeps the table in place while the next page is pending without showing an empty result', () => {
  useQuery.mockReturnValue({ isPending: true, isFetching: true })
  const html = renderJournal()
  expect(html).toContain('<table')
  expect(html).not.toContain('Инциденты не найдены')
})

function DetailRoute() {
  const { id } = useParams()
  return id ? <IncidentDetailPage user="demo_mod" id={id} /> : null
}

function renderDetail(id: string) {
  return renderToStaticMarkup(<MemoryRouter initialEntries={[`/security/incidents/${id}`]}>
    <Routes>
      <Route path="/security/incidents" element={<IncidentsPage user="demo_mod" viewing />}>
        <Route path=":id" element={<DetailRoute />} />
      </Route>
    </Routes>
  </MemoryRouter>)
}

test('renders a direct incident URL inside the journal route with available material links', async () => {
  useQuery.mockReturnValue({ data: await getMockIncident('demo-incident-1').json() })
  const html = renderDetail('demo-incident-1')
  expect(html).toContain('href="/security/incidents"')
  expect(html).toContain('Общая информация')
  expect(html).toContain('<dt>Дата и время (UTC)</dt><dd><time dateTime="2026-12-19T16:21:07.000Z">19.12.2026 16:21:07</time></dd>')
  expect(html).toContain('19.12.2026 16:21:07 UTC</time>')
  expect(html).toContain('<dt>Пользователь</dt><dd>Демо-пользователь 1</dd>')
  expect(html).toContain('<dt>Модель</dt><dd>Демо-модель 1</dd>')
  expect(html).toContain('<dt>Код ошибки</dt><dd>—</dd>')
  expect(html).toContain('Синтетическое исходное сообщение.')
  expect(html).toContain('href="/security/incidents/demo-incident-1/chat"')
  expect(html).toContain('href="/security/incidents/demo-incident-1/context"')
  expect(html).toContain('href="/security/incidents/demo-incident-1/files"')
  expect(html).not.toContain('Период (UTC)')
})

test('shows unavailable data and does not offer links to unavailable materials', async () => {
  useQuery.mockReturnValue({ data: await getMockIncident('demo-incident-4').json() })
  const html = renderDetail('demo-incident-4')
  expect(html).toContain('Сообщение недоступно')
  expect(html).toContain('<dt>Пользователь</dt><dd>demo-user-4</dd>')
  expect(html).toContain('<dt>Модель</dt><dd>—</dd>')
  expect(html).toContain('<dt>Правила DLP</dt><dd>—</dd>')
  expect(html).toContain('Техническая ошибка')
  expect(html).toContain('DLP_UNAVAILABLE')
  expect(html).toContain('<strong>Связанный чат</strong>')
  expect(html.match(/>Недоступно<\/span>/g)).toHaveLength(3)
  expect(html).not.toContain('href="/security/incidents/demo-incident-4/')
})

test.each([null, '   '])('uses the incident user ID for a missing summary name (%s)', async name => {
  const detail: IncidentDetail = await getMockIncident('demo-incident-1').json()
  detail.incident.user_display_name = name
  useQuery.mockReturnValue({ data: detail })
  expect(renderDetail('demo-incident-1')).toContain('<dt>Пользователь</dt><dd>demo-user-1</dd>')
})

test('renders complete long IDs and all rule IDs from the incident', async () => {
  const detail: IncidentDetail = await getMockIncident('demo-incident-2').json()
  expect(detail.incident.rule_ids).toHaveLength(2)
  useQuery.mockReturnValue({ data: detail })
  const html = renderDetail('demo-incident-2')
  expect(html).toContain(`<dt>Правила DLP</dt><dd>${detail.incident.rule_ids.join(', ')}</dd>`)
  expect(html).toContain(`<dt>Модель</dt><dd>${detail.incident.model_id}</dd>`)
})

test.each([
  ['demo-incident-3', false, true],
  ['demo-incident-11', true, false],
] as const)('handles context and chat availability independently for %s', async (id, context, chat) => {
  useQuery.mockReturnValue({ data: await getMockIncident(id).json() })
  const html = renderDetail(id)
  expect(html.includes(`href="/security/incidents/${id}/context"`)).toBe(context)
  expect(html.includes(`href="/security/incidents/${id}/chat"`)).toBe(chat)
  expect(html.includes(`href="/security/incidents/${id}/files"`)).toBe(chat)
})

test('hides cached protected content when opening an unavailable incident', async () => {
  useQuery.mockReturnValue({
    isError: true, error: new ApiError('http', 404), data: await getMockIncident('demo-incident-1').json(),
  })
  const html = renderDetail('demo-incident-1')
  expect(html).toContain('Раздел недоступен')
  expect(html).not.toContain('Синтетическое исходное сообщение.')
})
