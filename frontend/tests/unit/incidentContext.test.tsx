import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { createMock } from '../../src/app/dev/authMock'
import { getMockIncident, mockIncidentMaterial } from '../../src/app/dev/incidentsMock'
import { getIncidentContext } from '../../src/features/incidents/api/incidentsApi'
import { IncidentContextPage } from '../../src/features/incidents/components/IncidentContextPage'

const { useQuery } = vi.hoisted(() => ({ useQuery: vi.fn() }))
vi.mock('@tanstack/react-query', () => ({ useQuery }))

const origin = 'https://ui.test'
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

function renderContext(id: string) {
  return renderToStaticMarkup(<MemoryRouter><IncidentContextPage user="demo_mod" id={id} /></MemoryRouter>)
}

test.each(['demo_admin', 'demo_mod'])('reads context pages in order for %s', async account => {
  await login(account)
  const first = await getIncidentContext('demo-incident-1')
  expect(first.items).toHaveLength(20)
  expect(first.next_cursor).toBeTruthy()
  const last = await getIncidentContext('demo-incident-1', first.next_cursor)
  expect(last.items).toHaveLength(3)
  expect(last.next_cursor).toBeUndefined()
  const checks = [...first.items, ...last.items]
  expect(new Set(checks.map(item => item.check_id)).size).toBe(23)
  expect(checks.slice(0, 3).map(item => item.delivery)).toEqual(['not_sent', 'attempted_unknown', 'provider_responded'])
  expect(checks[0]?.model_id).toBeNull()
  expect(checks[0]?.fragments[0]?.text).toBe('  Синтетический фрагмент с исходными отступами.\n\n<demo> & текст.  ')
})

test('requires a staff role and distinguishes missing, expired and empty context', async () => {
  await login('demo_user')
  await expect(getIncidentContext('demo-incident-1')).rejects.toMatchObject({ status: 403 })
  await login('demo_mod')
  await expect(getIncidentContext('missing')).rejects.toMatchObject({ status: 404 })
  await expect(getIncidentContext('demo-incident-3')).rejects.toMatchObject({ status: 410 })
  await expect(getIncidentContext('demo-incident-2')).resolves.toEqual({ items: [] })
  await expect(getIncidentContext('demo-incident-11')).resolves.toMatchObject({ items: expect.any(Array) })
})

test('renders literal fragments in API order, nullable model and distinct delivery labels', async () => {
  const detail = await getMockIncident('demo-incident-1').json()
  const data = await mockIncidentMaterial('demo-incident-1', 'context', new URLSearchParams({ limit: '3' })).json()
  useQuery.mockReturnValueOnce({ isSuccess: true, data: detail }).mockReturnValueOnce({ isSuccess: true, data })
  const html = renderContext('demo-incident-1')
  expect(html).toContain('href="/security/incidents/demo-incident-1"')
  expect(html).toContain('<dt>Модель</dt><dd>—</dd>')
  expect(html).toContain('<dt>Статус отправки контекста</dt><dd>Не отправлен</dd>')
  expect(html).toContain('<dt>Статус отправки контекста</dt><dd>Результат неизвестен</dd>')
  expect(html).toContain('<dt>Статус отправки контекста</dt><dd>Ответ получен</dd>')
  expect(html).toContain('  Синтетический фрагмент с исходными отступами.\n\n&lt;demo&gt; &amp; текст.  ')
  expect(html).toContain('ДлинныйФрагментБезПробелов'.repeat(24))
  expect(html.indexOf('demo-fragment-2')).toBeLessThan(html.indexOf('demo-fragment-long-identifier'))
  expect(html).toContain('Страницы обработанного контекста')
  expect(html).toContain('<h2>Проверка DLP № 3</h2>')
  expect(html).toContain('<h3>Фрагменты контекста</h3>')
  expect(html).toContain('<h4>Фрагмент 2</h4>')
  expect(html).toContain('title="demo-fragment-2"')
})

test('does not request the context when unavailable and handles a successful empty response', async () => {
  const unavailable = await getMockIncident('demo-incident-3').json()
  useQuery.mockReturnValueOnce({ isSuccess: true, data: unavailable }).mockReturnValueOnce({ isPending: true })
  expect(renderContext('demo-incident-3')).toContain('Контекст недоступен')
  expect(useQuery).toHaveBeenLastCalledWith(expect.objectContaining({ enabled: false }))
  const available = await getMockIncident('demo-incident-2').json()
  useQuery.mockReturnValueOnce({ isSuccess: true, data: available }).mockReturnValueOnce({ isSuccess: true, data: { items: [] } })
  expect(renderContext('demo-incident-2')).toContain('Записей обработанного контекста нет')
})

test.each([403, 404, 410])('hides cached context on HTTP %s', async status => {
  const detail = await getMockIncident('demo-incident-1').json()
  const data = await mockIncidentMaterial('demo-incident-1', 'context', new URLSearchParams({ limit: '1' })).json()
  useQuery.mockReturnValueOnce({ isSuccess: true, data: detail }).mockReturnValueOnce({
    isError: true, error: new ApiError('http', status), data,
  })
  const html = renderContext('demo-incident-1')
  expect(html).toContain(status === 410 ? 'Срок доступа к контексту истёк' : 'Контекст недоступен')
  expect(html).not.toContain('Синтетический фрагмент')
})
