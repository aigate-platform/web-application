import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { createMock } from '../../src/app/dev/authMock'
import { activeCabinet, incidentsPath, isIncidentPath, sectionPath } from '../../src/app/router/navigation'
import { getIncident, listIncidents } from '../../src/features/incidents/api/incidentsApi'
import { formatIncidentDate, incidentPeriod } from '../../src/features/incidents/model/incidentDates'

const origin = 'https://ui.test'
let transport: ReturnType<typeof createMock>

async function login(account: string) {
  const result = await transport(new URL('/api/v1/auth/login', origin), {
    method: 'POST', body: JSON.stringify({ login: account, password: 'Demo-Access-2026' }),
  })
  expect(result.status).toBe(200)
}

beforeEach(() => {
  transport = createMock()
  vi.stubGlobal('location', { origin })
  vi.stubGlobal('fetch', transport)
})

afterEach(() => vi.unstubAllGlobals())

test.each([['demo_admin', 'administrator'], ['demo_mod', 'moderator']] as const)(
  'lists server pages for %s and keeps the journal selected on the incident route', async (account, role) => {
    await login(account)
    let cursor: string | undefined
    const all = []
    for (const size of [10, 10, 10, 10, 6]) {
      const page = await listIncidents({}, cursor)
      expect(page.items).toHaveLength(size)
      if (size === 10) expect(page.next_cursor).toBeTruthy()
      all.push(...page.items)
      cursor = page.next_cursor
    }
    expect(cursor).toBeUndefined()
    expect(new Set(all.map(item => item.incident_id)).size).toBe(46)
    expect(new Set(all.map(item => item.delivery))).toEqual(new Set(['not_sent', 'attempted_unknown', 'provider_responded']))
    const errors = all.filter(item => item.kind === 'technical_error')
    expect(errors.some(item => item.model_id === null)).toBe(true)
    expect(errors.some(item => item.model_id !== null)).toBe(true)

    const item = all[0]
    expect.assert(item)
    const detail = incidentsPath + '/' + item.incident_id
    expect(isIncidentPath(detail)).toBe(true)
    expect(isIncidentPath(detail + '/context')).toBe(true)
    expect(isIncidentPath(incidentsPath + '/a/extra')).toBe(false)
    expect(sectionPath(detail)).toBe(incidentsPath)
    expect(activeCabinet(role, detail)).toBe(activeCabinet(role, incidentsPath))
    expect(activeCabinet('user', detail)).toBeUndefined()
    expect(activeCabinet('user', detail + '/context')).toBeUndefined()
    await expect(getIncident(item.incident_id)).resolves.toMatchObject({
      incident: item, original_message: { request_id: item.request_id, role: 'user' },
      chat_available: true, context_available: true,
    })
  },
)

test('sends UTC and incident kind filters before applying the server cursor', async () => {
  await login('demo_mod')
  const fetch = vi.fn(transport)
  vi.stubGlobal('fetch', fetch)
  const period = incidentPeriod('2026-12-19', '2026-12-19')
  const page = await listIncidents({ ...period, kind: 'technical_error' })
  const call = fetch.mock.calls[0]
  expect.assert(call)
  expect(Object.fromEntries(call[0].searchParams)).toEqual({
    from: '2026-12-19T00:00:00.000Z', to: '2026-12-19T23:59:59.999Z',
    kind: 'technical_error', limit: '10',
  })
  expect(page.items.map(({ incident_id }) => incident_id)).toEqual(['demo-incident-4'])
  expect((await listIncidents(incidentPeriod(null, '2026-12-01'))).items).toEqual([])
  const first = await listIncidents({ kind: 'masking' })
  const next = await listIncidents({ kind: 'masking' }, first.next_cursor)
  expect(next.items).toHaveLength(10)
  expect(next.items.every(({ kind }) => kind === 'masking')).toBe(true)
  expect(next.next_cursor).toBeTruthy()
})

test('requires a valid session and denies the journal to an ordinary user', async () => {
  await expect(listIncidents({})).rejects.toMatchObject({ status: 401 })
  await expect(getIncident('demo-incident-1')).rejects.toMatchObject({ status: 401 })
  await login('demo_user')
  await expect(listIncidents({})).rejects.toMatchObject({ status: 403 })
  await expect(getIncident('demo-incident-1')).rejects.toMatchObject({ status: 403 })
  expect(activeCabinet('user', incidentsPath)).toBeUndefined()
})

test('returns unavailable material as flags and rejects a missing incident', async () => {
  await login('demo_mod')
  await expect(getIncident('demo-incident-4')).resolves.toMatchObject({
    incident: { model_id: null, error_code: 'DLP_UNAVAILABLE' }, original_message: null,
    chat_available: false, context_available: false,
  })
  await expect(getIncident('missing')).rejects.toMatchObject({ status: 404 })
})

test('formats date and time in UTC even when the source has an offset', () => {
  expect(formatIncidentDate('2026-12-19T00:01:02+05:00')).toEqual({ date: '18.12.2026', time: '19:01:02' })
})
