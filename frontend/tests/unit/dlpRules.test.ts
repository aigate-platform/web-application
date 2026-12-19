import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { ApiError } from '../../src/api/errors'
import { clearCsrfToken, setCsrfToken } from '../../src/api/csrf'
import { createMock } from '../../src/app/dev/authMock'
import { activeCabinet } from '../../src/app/router/navigation'
import { dlpRulesApi, type Rule } from '../../src/features/dlpRules/api/dlpRulesApi'
import {
  createDefinition, dataTypeError, dataTypeOptions, editDefinition, editableRule, readRuleDefinition,
  requiredRuleTextErrors, ruleDetails, ruleIdError, validRuleId,
} from '../../src/features/dlpRules/model/ruleDefinition'
import { ruleMatches, ruleName } from '../../src/features/dlpRules/model/ruleList'

const origin = 'https://ui.test'
const definition = createDefinition({
  id: 'demo.new', name: 'Тестовое правило', dataType: 'DATA_TYPE_CUSTOM',
  regex: 'ITEM-[0-9]+', placeholder: 'ITEM', banlist: ['ITEM-0'],
})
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

test('lists both rule origins and their enabled states for an administrator', async () => {
  await login()
  expect(activeCabinet('administrator', '/admin/dlp/rules')).toBeDefined()
  const { items } = await dlpRulesApi.list()
  expect(items).toEqual(expect.arrayContaining([
    expect.objectContaining({ source: 'builtin', enabled: true }),
    expect.objectContaining({ source: 'custom', enabled: false }),
  ]))
  expect(items.every(rule => readRuleDefinition(rule.definition)?.id === rule.rule_id)).toBe(true)
})

test('filters locally by name and identifier without using an identifier as the display name', () => {
  const rule: Rule = { rule_id: 'demo.order', source: 'custom', enabled: true, definition: { name: 'Номер заказа клиента' } }
  expect(ruleMatches(rule, '  ЗАКАЗА ')).toBe(true)
  expect(ruleMatches(rule, 'DEMO.ORD')).toBe(true)
  expect(ruleMatches(rule, 'договор')).toBe(false)
  expect(ruleName({ ...rule, definition: {} })).toBe('Без названия')
})

test('creates, edits, toggles and removes a custom rule reflected in subsequent lists', async () => {
  await login()
  const created = await dlpRulesApi.create({ definition })
  expect(created).toEqual({ rule_id: 'demo.new', source: 'custom', enabled: true, definition })
  expect((await dlpRulesApi.list()).items).toContainEqual(created)
  const fields = editableRule(created)
  expect.assert(fields)
  expect(fields.banlist).toEqual(['ITEM-0'])
  const changed = editDefinition(created, {
    ...fields, dataType: 'DATA_TYPE_PERSONAL_DATA', regex: 'DOC-[0-9]+', placeholder: 'DOC', banlist: ['DOC-000'],
  })
  expect.assert(changed)
  const edited = await dlpRulesApi.update(created.rule_id, { definition: changed })
  expect(edited.definition).toEqual({
    ...definition, dataType: 'DATA_TYPE_PERSONAL_DATA', regex: 'DOC-[0-9]+',
    masking: { placeholder: 'DOC', captureGroups: [] }, banlist: ['DOC-000'],
  })
  const disabled = await dlpRulesApi.update(created.rule_id, { enabled: false })
  expect((await dlpRulesApi.list()).items).toContainEqual({ ...edited, enabled: false })
  expect(disabled).toEqual({ ...edited, enabled: false })
  await dlpRulesApi.remove(created.rule_id)
  expect((await dlpRulesApi.list()).items.some(rule => rule.rule_id === created.rule_id)).toBe(false)
})

test('permits toggling built-in rules and rejects definition changes and deletion', async () => {
  await login()
  const { items: [builtin] } = await dlpRulesApi.list()
  expect.assert(builtin)
  expect(editableRule(builtin)).toBeUndefined()
  await expect(dlpRulesApi.update(builtin.rule_id, { enabled: false })).resolves.toEqual({ ...builtin, enabled: false })
  await expect(dlpRulesApi.update(builtin.rule_id, { definition })).rejects.toMatchObject({ status: 403 })
  await expect(dlpRulesApi.remove(builtin.rule_id)).rejects.toMatchObject({ status: 403 })
  await expect(dlpRulesApi.update(builtin.rule_id, { enabled: true })).resolves.toEqual(builtin)
})

test('preserves hidden values and the wire representation when changing visible fields', () => {
  const original: Rule = {
    rule_id: 'demo.saved', source: 'custom', enabled: false,
    definition: {
      rule_id: 'demo.saved', regex: 'DEMO([0-9]+)', data_type: 6, validators: ['entropy'],
      group: 'samples', keywords: ['DEMO'], entropy: 2, banlist: ['DEMO00'],
      min_length: 6, masking: { placeholder: 'DEMO', capture_groups: [1] }, enabled: false, source: 'custom',
    },
  }
  const fields = editableRule(original)
  expect.assert(fields)
  expect(fields).toMatchObject({ dataType: 'DATA_TYPE_CUSTOM', banlist: ['DEMO00'], regex: 'DEMO([0-9]+)' })
  expect(editDefinition(original, { ...fields, banlist: [...fields.banlist] })).toBeUndefined()
  expect(editDefinition(original, { ...fields, id: 'demo.other' })).toBeUndefined()
  expect(editDefinition(original, {
    ...fields, name: 'Правило', dataType: 'DATA_TYPE_IP_ADDRESSES', placeholder: '', banlist: [],
  })).toEqual({
    rule_id: 'demo.saved', regex: 'DEMO([0-9]+)', data_type: 4, validators: ['entropy'],
    group: 'samples', keywords: ['DEMO'], entropy: 2, banlist: [],
    min_length: 6, masking: { capture_groups: [1] }, name: 'Правило',
  })
  expect(editableRule({ ...original, definition: { ...original.definition, other: true } })).toBeUndefined()
  expect(readRuleDefinition({ ...original.definition, ruleId: 'demo.other' })).toBeUndefined()
})

test.each(dataTypeOptions)('accepts $value and its protobuf number', ({ value }) => {
  const numeric = dataTypeOptions.findIndex(option => option.value === value) + 1
  expect(dataTypeError(value)).toBeUndefined()
  expect(readRuleDefinition({ ...definition, dataType: value })?.dataType).toBe(value)
  expect(readRuleDefinition({ ...definition, dataType: numeric })?.dataType).toBe(value)
})

test('projects only visible rule details even if an extra field prevents editing', () => {
  expect(ruleDetails({
    data_type: 5, regex: 'REQ-[0-9]{6}', banlist: ['REQ-000000'],
    masking: { placeholder: 'REQUEST_NUMBER', capture_groups: [1] },
    group: 'requests', minLength: 10, extra: true,
  })).toEqual({
    category: 'Персональные данные', regex: 'REQ-[0-9]{6}',
    banlist: ['REQ-000000'], placeholder: 'REQUEST_NUMBER',
  })
  expect(ruleDetails({ dataType: 'DATA_TYPE_CUSTOM' }).category).toBe('Пользовательские данные')
  expect(ruleDetails({ dataType: 0, regex: '', masking: { placeholder: '' } })).toEqual({
    category: undefined, regex: undefined, banlist: [], placeholder: undefined,
  })
})

test('distinguishes missing and invalid required form values', () => {
  expect(ruleIdError('')).toBe('Укажите идентификатор правила')
  expect(ruleIdError('   ')).toBe('Укажите идентификатор правила')
  expect(ruleIdError('Demo.rule')).toMatch(/строчных латинских букв/)
  expect(ruleIdError('demo id')).toMatch(/строчных латинских букв/)
  expect(ruleIdError('a'.repeat(129))).toMatch(/128/)
  expect(ruleIdError('.')).toMatch(/не может быть/)
  expect(ruleIdError('..')).toMatch(/не может быть/)
  expect(ruleIdError('a')).toBeUndefined()
  expect(ruleIdError('demo.rule_1-2')).toBeUndefined()
  expect(dataTypeError(undefined)).toBe('Выберите категорию данных')
  expect(dataTypeError('DATA_TYPE_UNSPECIFIED')).toBe('Выберите допустимую категорию данных')
  expect(dataTypeError('UNKNOWN')).toBe('Выберите допустимую категорию данных')
})

test('creates a rule with neutral defaults and empty or omitted exclusions', async () => {
  const fields = {
    id: 'demo.minimal', dataType: 'DATA_TYPE_CUSTOM', name: 'Правило', regex: ' DOC ', placeholder: 'DOC',
  } as const
  const minimal = createDefinition({ ...fields, banlist: [] })
  expect(minimal).toEqual({
    ruleId: 'demo.minimal', dataType: 'DATA_TYPE_CUSTOM', name: 'Правило', regex: ' DOC ', banlist: [],
    group: '', keywords: [], validators: [], minLength: 0, entropy: 0, masking: { placeholder: 'DOC', captureGroups: [] },
  })
  await login()
  await expect(dlpRulesApi.create({ definition: minimal })).resolves.toMatchObject({ definition: minimal })
  await expect(dlpRulesApi.create({ definition: { ...minimal, ruleId: 'demo.no-banlist', banlist: undefined } }))
    .resolves.toMatchObject({ rule_id: 'demo.no-banlist' })
  await expect(dlpRulesApi.update(fields.id, { definition: { ...minimal, banlist: undefined } })).resolves.toMatchObject({
    definition: { ruleId: fields.id, regex: ' DOC ' },
  })
})

test('shows field-specific errors for legacy text fields and rejects blank text on create and edit', async () => {
  const legacy: Rule = {
    rule_id: 'demo.legacy', source: 'custom', enabled: false,
    definition: { ruleId: 'demo.legacy', dataType: 'DATA_TYPE_CUSTOM' },
  }
  const fields = editableRule(legacy)
  expect.assert(fields)
  expect(requiredRuleTextErrors(fields)).toEqual([
    { name: 'name', errors: ['Укажите название правила'] },
    { name: 'regex', errors: ['Укажите регулярное выражение (RE2)'] },
    { name: 'placeholder', errors: ['Укажите метку маскирования'] },
  ])
  expect(requiredRuleTextErrors({ ...fields, name: 'Правило', regex: ' \t\n', placeholder: 'DOC' })).toEqual([
    { name: 'regex', errors: ['Укажите регулярное выражение (RE2)'] },
  ])
  await login()
  const created = await dlpRulesApi.create({ definition })
  for (const value of [undefined, '', ' \t\n']) {
    for (const invalid of [{ ...definition, name: value }, { ...definition, regex: value },
      { ...definition, masking: { placeholder: value } }]) {
      await expect(dlpRulesApi.create({ definition: { ...invalid, ruleId: 'demo.invalid' } }))
        .rejects.toMatchObject({ status: 422 })
      await expect(dlpRulesApi.update(created.rule_id, { definition: invalid, enabled: false }))
        .rejects.toMatchObject({ status: 422 })
    }
  }
  const { items } = await dlpRulesApi.list()
  expect(items).toContainEqual(created)
  expect(items.some(rule => rule.rule_id === 'demo.invalid')).toBe(false)
})

test('rejects invalid definitions, empty updates, and conflicting IDs', async () => {
  expect(validRuleId(undefined)).toBe(false)
  expect(validRuleId('a'.repeat(128))).toBe(true)
  expect(validRuleId('a'.repeat(129))).toBe(false)
  expect(validRuleId('demo.new\n')).toBe(false)
  await login()
  const { items: before } = await dlpRulesApi.list()
  for (const invalid of [{}, { ...definition, regex: 42 }, { ...definition, ruleId: 'INVALID ID' },
    { ...definition, ruleId: '' }, { ...definition, ruleId: '.' }, { ...definition, ruleId: '..' },
    { ...definition, ruleId: 'a'.repeat(129) }, { ...definition, dataType: undefined },
    { ...definition, dataType: 'DATA_TYPE_UNSPECIFIED' }, { ...definition, dataType: 0 },
    { ...definition, banlist: [42] }, { ...definition, masking: { captureGroups: ['1'] } },
    { ...definition, source: 'custom' }, { ...definition, enabled: false }]) {
    await expect(dlpRulesApi.create({ definition: invalid })).rejects.toMatchObject({ status: 422 })
  }
  expect((await dlpRulesApi.list()).items).toEqual(before)
  await expect(dlpRulesApi.update('demo.custom', {})).rejects.toMatchObject({ status: 422 })
  await expect(dlpRulesApi.update('demo.custom', { enabled: true, definition })).rejects.toMatchObject({ status: 422 })
  expect((await dlpRulesApi.list()).items.find(rule => rule.rule_id === 'demo.custom')?.enabled).toBe(false)
  await expect(dlpRulesApi.create({ definition: { ...definition, ruleId: 'demo.reference' } }))
    .rejects.toMatchObject({ status: 409, dto: { code: 'STATE_CONFLICT' } })
})

test.each([['user', 'demo_user'], ['moderator', 'demo_mod']] as const)(
  'denies all rule operations for %s', async (role, loginName) => {
    await login(loginName)
    expect(activeCabinet(role, '/admin/dlp/rules')).toBeUndefined()
    await expect(dlpRulesApi.list()).rejects.toMatchObject({ status: 403 })
    await expect(dlpRulesApi.create({ definition })).rejects.toMatchObject({ status: 403 })
    await expect(dlpRulesApi.update('demo.custom', { enabled: true })).rejects.toMatchObject({ status: 403 })
    await expect(dlpRulesApi.remove('demo.custom')).rejects.toMatchObject({ status: 403 })
  },
)

test('requires a session and CSRF for mutations and surfaces unavailable services', async () => {
  await expect(dlpRulesApi.list()).rejects.toMatchObject({ status: 401 })
  await login()
  setCsrfToken('invalid')
  await expect(dlpRulesApi.remove('demo.custom')).rejects.toMatchObject({ status: 403, dto: { code: 'CSRF_INVALID' } })
  await login()
  vi.stubGlobal('fetch', () => new Response(null, { status: 503 }))
  await expect(dlpRulesApi.list()).rejects.toBeInstanceOf(ApiError)
  await expect(dlpRulesApi.create({ definition })).rejects.toMatchObject({ status: 503 })
})
