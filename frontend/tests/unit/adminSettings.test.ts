import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { createMock } from '../../src/app/dev/authMock'
import { activeCabinet } from '../../src/app/router/navigation'
import { clearCsrfToken, setCsrfToken } from '../../src/api/csrf'
import { adminSettingsApi } from '../../src/features/adminSettings/api/adminSettingsApi'
import {
  day, fileSizeError, gigabyte, megabyte, readUnits, retentionError, retentionHint,
  settingsPatch, toForm, validThresholds,
} from '../../src/features/adminSettings/model/settingsForm'
import { filesApi } from '../../src/features/files/api/filesApi'

const origin = 'https://ui.test'
let transport: ReturnType<typeof createMock>

async function login(account = 'demo_admin') {
  const response = await transport(new URL('/api/v1/auth/login', origin), {
    method: 'POST', body: JSON.stringify({ login: account, password: 'Demo-Access-2026' }),
  })
  expect(response.status).toBe(200)
  setCsrfToken((await response.json()).csrf_token)
}

beforeEach(() => {
  transport = createMock()
  vi.stubGlobal('location', { origin })
  vi.stubGlobal('fetch', transport)
})

afterEach(() => {
  clearCsrfToken()
  vi.unstubAllGlobals()
})

test('loads all settings for an administrator and copies the response into form values', async () => {
  await login()
  expect(activeCabinet('administrator', '/admin/settings')).toBeDefined()
  const settings = await adminSettingsApi.get()
  expect(settings).toMatchObject({
    system_prompt: expect.any(String),
    compression: { enabled: true, mode: 'gentle' },
    caveman_mode: 'lite',
    file_limits: { max_user_bytes: 20_000_000_000, max_file_bytes: 10_000_000, max_attachments: 10 },
    retention: {
      chat_retention_seconds: 30 * 86_400, incident_retention_seconds: 90 * 86_400,
      audit_retention_seconds: 180 * 86_400, sent_context_retention_seconds: 90 * 86_400,
    },
    quota_warning_percentages: [20, 10],
  })
  expect((await filesApi.settings()).file_limits).toEqual(settings.file_limits)
  expect(toForm(settings).file_limits).toEqual({ max_file_bytes: '10', max_user_bytes: '20', max_attachments: 10 })
  expect(toForm(settings).retention.chat_retention_seconds).toBe('30')
  expect(toForm(settings).quota_warning_percentages).toEqual([20, 10])
})

test('saves changed top-level fields, replaces changed blocks as a whole and preserves other values', async () => {
  await login()
  await adminSettingsApi.update({ compression: { enabled: true, mode: 'gentle', parameters: {} } })
  const original = await adminSettingsApi.get()
  const form = toForm(original)
  const changes = settingsPatch(original, {
    ...form, system_prompt: '', quota_warning_percentages: [],
    file_limits: { ...form.file_limits, max_attachments: 3 },
    retention: { ...form.retention, chat_retention_seconds: '0,5' },
    compression: { enabled: false, mode: 'gentle' },
  })
  expect(changes).toEqual({
    system_prompt: '', quota_warning_percentages: [],
    file_limits: { ...original.file_limits, max_attachments: 3 },
    retention: { ...original.retention, chat_retention_seconds: 43_200 },
    compression: { enabled: false, mode: 'gentle', parameters: {} },
  })
  expect.assert(changes)
  const saved = await adminSettingsApi.update(changes)
  expect(saved).toEqual({ ...original, ...changes })
  expect(await adminSettingsApi.get()).toEqual(saved)
  expect((await filesApi.settings()).file_limits).toEqual(saved.file_limits)
  expect(settingsPatch(saved, toForm(saved))).toEqual({})
})

test('validates individual percentages and accepts an empty list', () => {
  expect(validThresholds([100, 1, 25])).toBe(true)
  expect(validThresholds([])).toBe(true)
  for (const invalid of [[0], [101], [1.5], [20, 20], ['10']]) {
    expect(validThresholds(invalid)).toBe(false)
  }
})

test('accepts all 100 distinct warning thresholds in the form and API', async () => {
  await login()
  const original = await adminSettingsApi.get()
  const thresholds = Array.from({ length: 100 }, (_, index) => index + 1)
  expect(validThresholds(thresholds)).toBe(true)
  const patch = settingsPatch(original, { ...toForm(original), quota_warning_percentages: thresholds })
  expect(patch).toEqual({ quota_warning_percentages: thresholds })
  expect.assert(patch)
  await expect(adminSettingsApi.update(patch)).resolves.toMatchObject({ quota_warning_percentages: thresholds })
  await expect(adminSettingsApi.get()).resolves.toMatchObject({ quota_warning_percentages: thresholds })
})

test('reports separate messages for missing sizes, nonpositive sizes and excess precision', () => {
  const message = (value: string) => fileSizeError(value, megabyte, 10_000_000)
  expect(message('  ')).toBe('Укажите размер')
  expect(message('0,00')).toBe('Размер должен быть больше нуля')
  expect(message('-0,1')).toBe('Размер должен быть больше нуля')
  expect(message('0,0000001')).toBe('Уменьшите число знаков после запятой')
  expect(message('1,2.3')).toBe('Введите число')
  expect(message('0,000001')).toBeUndefined()
  expect(fileSizeError('0,000000001', gigabyte, 20_000_000_000)).toBeUndefined()
})
test('retains odd bytes and seconds in unchanged and partially edited settings groups', async () => {
  await login()
  const settings = await adminSettingsApi.get()
  const original = {
    ...settings,
    file_limits: { ...settings.file_limits, max_file_bytes: 10_000_001, max_user_bytes: 20_000_000_123 },
    retention: { ...settings.retention, chat_retention_seconds: 1, audit_retention_seconds: 86_401 },
  }
  const form = toForm(original)
  expect(form.file_limits.max_file_bytes).toBe('10,000001')
  expect(form.file_limits.max_user_bytes).toBe('20,000000123')
  expect(form.retention.chat_retention_seconds).toBe('0,000011574074')
  expect(settingsPatch(original, form)).toEqual({})
  expect(settingsPatch(original, { ...form, system_prompt: 'Новый промпт' })).toEqual({ system_prompt: 'Новый промпт' })
  expect(settingsPatch(original, {
    ...form,
    file_limits: { ...form.file_limits, max_file_bytes: '10,000002' },
    retention: { ...form.retention, chat_retention_seconds: '1.25' },
  })).toEqual({
    file_limits: { ...original.file_limits, max_file_bytes: 10_000_002 },
    retention: { ...original.retention, chat_retention_seconds: 108_000 },
  })
})

test('converts exact decimal units and rejects fractional bytes and invalid sizes', () => {
  expect(readUnits('0,000001', megabyte, 10_000_000)).toBe(1)
  expect(readUnits('0.000000001', gigabyte, 20_000_000_000)).toBe(1)
  expect(readUnits('1,000011574074', day, 86_400)).toBe(86_401)
  expect(readUnits('1,2345678', megabyte, 10_000_000)).toBeUndefined()
  expect(readUnits('0.0000000001', gigabyte, 20_000_000_000)).toBeUndefined()
  for (const invalid of ['', '0', '-1', '1e2', '1,2.3', '9007199255']) {
    expect(readUnits(invalid, gigabyte, 20_000_000_000)).toBeUndefined()
  }
})

test.each([
  ['0,5', 43_200, '12 часов'],
  ['0,25', 21_600, '6 часов'],
  ['1,5', 129_600, '1 день 12 часов'],
  ['1,75', 151_200, '1 день 18 часов'],
  ['2.001', 172_886, '2 дня 1 минута 26 секунд'],
  ['0,999999', 86_400, '1 день'],
])('explains %s days using the seconds sent in PATCH', async (input, seconds, hint) => {
  await login()
  const original = await adminSettingsApi.get()
  const form = toForm(original)
  expect(retentionError(input, original.retention.chat_retention_seconds)).toBeUndefined()
  expect(retentionHint(input, original.retention.chat_retention_seconds)).toBe(hint)
  expect(settingsPatch(original, {
    ...form, retention: { ...form.retention, chat_retention_seconds: input },
  })).toEqual({ retention: { ...original.retention, chat_retention_seconds: seconds } })
})

test('hides the retention hint for whole days, empty input and invalid values', () => {
  for (const whole of ['2', '2,0', '2.000']) {
    expect(retentionHint(whole, day)).toBeUndefined()
    expect(retentionError(whole, day)).toBeUndefined()
  }
  for (const empty of [undefined, '', '  ']) {
    expect(retentionHint(empty, day)).toBeUndefined()
    expect(retentionError(empty, day)).toBe('Укажите срок хранения')
  }
  for (const invalid of ['0', '-0,5', '0,000001', '1,2.3', 'текст']) {
    expect(retentionHint(invalid, day)).toBeUndefined()
    expect(retentionError(invalid, day)).toBe('Введите допустимый срок хранения')
  }
  expect(retentionHint('1,000011574074', 86_401)).toBe('1 день 1 секунда')
})
test('rejects invalid PATCH bodies atomically', async () => {
  await login()
  const original = await adminSettingsApi.get()
  for (const invalid of [
    {}, { unknown: true }, { system_prompt: null },
    { file_limits: { max_attachments: 3 } },
    { file_limits: { ...original.file_limits, max_file_bytes: 0 } },
    { retention: { ...original.retention, audit_retention_seconds: 1.5 } },
    { compression: { enabled: true, mode: 'off' } },
    { compression: { enabled: true, mode: 'gentle', parameters: { extra: 1 } } },
    { caveman_mode: 'gentle' }, { quota_warning_percentages: [10, 10] },
  ]) {
    await expect(adminSettingsApi.update(invalid as Parameters<typeof adminSettingsApi.update>[0]))
      .rejects.toMatchObject({ status: 422, dto: { code: 'VALIDATION_ERROR' } })
  }
  expect(await adminSettingsApi.get()).toEqual(original)
})

test('handles failures loading and saving without replacing saved data', async () => {
  await login()
  const original = await adminSettingsApi.get()
  vi.stubGlobal('fetch', () => new Response(null, { status: 503 }))
  await expect(adminSettingsApi.get()).rejects.toMatchObject({ status: 503 })
  await expect(adminSettingsApi.update({ system_prompt: 'Новый промпт' })).rejects.toMatchObject({ status: 503 })
  vi.stubGlobal('fetch', transport)
  expect(await adminSettingsApi.get()).toEqual(original)
})

test.each([['user', 'demo_user'], ['moderator', 'demo_mod']] as const)(
  'denies page access and both operations for %s', async (role, account) => {
    await login(account)
    expect(activeCabinet(role, '/admin/settings')).toBeUndefined()
    await expect(adminSettingsApi.get()).rejects.toMatchObject({ status: 403 })
    await expect(adminSettingsApi.update({ system_prompt: 'Запрещено' })).rejects.toMatchObject({ status: 403 })
  },
)

test('requires a session and a valid CSRF token for a settings mutation', async () => {
  await expect(adminSettingsApi.get()).rejects.toMatchObject({ status: 401 })
  setCsrfToken('invalid')
  await expect(adminSettingsApi.update({ system_prompt: '' })).rejects.toMatchObject({ status: 401 })
  await login()
  setCsrfToken('invalid')
  await expect(adminSettingsApi.update({ system_prompt: '' }))
    .rejects.toMatchObject({ status: 403, dto: { code: 'CSRF_INVALID' } })
})
