import { isRecord } from '../../../api/errors'
import type { Rule } from '../api/dlpRulesApi'

export interface RuleFields {
  id: string
  name: string
  dataType: DataType
  regex: string
  placeholder: string
  banlist: string[]
}

const requiredRuleTextFields = ['name', 'regex', 'placeholder'] as const
type RequiredRuleTextField = typeof requiredRuleTextFields[number]
const requiredRuleTextMessages = {
  name: 'Укажите название правила',
  regex: 'Укажите регулярное выражение (RE2)',
  placeholder: 'Укажите метку маскирования',
}

export function requiredRuleTextError(field: RequiredRuleTextField, value: unknown): string | undefined {
  if (typeof value !== 'string' || !value.trim()) return requiredRuleTextMessages[field]
}

export function requiredRuleTextErrors(fields: RuleFields) {
  return requiredRuleTextFields.flatMap(name => {
    const message = requiredRuleTextError(name, fields[name])
    return message ? [{ name, errors: [message] }] : []
  })
}

export const validRuleId = (id: unknown): id is string =>
  typeof id === 'string' && id.length >= 1 && id.length <= 128 && !/[^a-z0-9_.-]/.test(id)

export function ruleIdError(id: unknown): string | undefined {
  if (id == null || (typeof id === 'string' && !id.trim())) return 'Укажите идентификатор правила'
  if (!validRuleId(id)) return 'Введите от 1 до 128 строчных латинских букв, цифр, точек, дефисов или подчёркиваний'
  // The public API uses the ID as a URL segment for updating and deleting rules.
  if (id === '.' || id === '..') return 'Идентификатор не может быть «.» или «..»'
}

export const dataTypeOptions = [
  { value: 'DATA_TYPE_CREDENTIALS', label: 'Учётные данные' },
  { value: 'DATA_TYPE_API_KEYS', label: 'Ключи API' },
  { value: 'DATA_TYPE_ACCESS_TOKENS', label: 'Токены доступа' },
  { value: 'DATA_TYPE_IP_ADDRESSES', label: 'IP-адреса' },
  { value: 'DATA_TYPE_PERSONAL_DATA', label: 'Персональные данные' },
  { value: 'DATA_TYPE_CUSTOM', label: 'Пользовательские данные' },
] as const
type DataType = typeof dataTypeOptions[number]['value']

export function dataTypeError(value: unknown): string | undefined {
  if (value == null || value === '') return 'Выберите категорию данных'
  if (!dataTypeOptions.some(option => option.value === value)) return 'Выберите допустимую категорию данных'
}

function readDataType(value: unknown): DataType | undefined {
  // Guardrails also accepts the protobuf enum numbers 1 through 6.
  return typeof value === 'number' ? dataTypeOptions[value - 1]?.value :
    dataTypeOptions.find(option => option.value === value)?.value
}

const has = Object.hasOwn
const only = (object: object, keys: string[]) => Object.keys(object).every(key => keys.includes(key))
const optional = (value: unknown, check: (value: unknown) => boolean) => value === undefined || check(value)
const string = (value: unknown) => typeof value === 'string'
const stringList = (value: unknown): value is string[] => Array.isArray(value) && value.every(string)
const integer = (value: unknown) => typeof value === 'number' && Number.isInteger(value)
const alias = (record: Record<string, unknown>, camel: string, snake: string) => record[camel] ?? record[snake]
const doubleAlias = (record: object, camel: string, snake: string) => has(record, camel) && has(record, snake)

export function ruleDetails(definition: Rule['definition']) {
  const dataType = readDataType(alias(definition, 'dataType', 'data_type'))
  const masking = isRecord(definition.masking) ? definition.masking : undefined
  return {
    category: dataTypeOptions.find(option => option.value === dataType)?.label,
    regex: typeof definition.regex === 'string' && definition.regex.length ? definition.regex : undefined,
    banlist: stringList(definition.banlist) ? definition.banlist.filter(entry => entry.length > 0) : [],
    placeholder: typeof masking?.placeholder === 'string' && masking.placeholder.trim() ? masking.placeholder : undefined,
  }
}

// D03 refers to commonGuardrailRule from the pinned Guardrails Swagger.
// The engine's JSON mapping also accepts protobuf field names.
export function readRuleDefinition(value: unknown): RuleFields | undefined {
  if (!isRecord(value) || !only(value, [
    'ruleId', 'rule_id', 'name', 'group', 'dataType', 'data_type', 'regex', 'keywords',
    'validators', 'minLength', 'min_length', 'entropy', 'banlist', 'masking', 'source', 'enabled',
  ])) return undefined

  const id = alias(value, 'ruleId', 'rule_id')
  const dataType = readDataType(alias(value, 'dataType', 'data_type'))
  if (!validRuleId(id) || !dataType || !optional(value.regex, string) ||
      doubleAlias(value, 'ruleId', 'rule_id') || doubleAlias(value, 'dataType', 'data_type') ||
      doubleAlias(value, 'minLength', 'min_length') ||
      !optional(value.name, string) || !optional(value.group, string) ||
      ![value.keywords, value.validators, value.banlist].every(list => optional(list, stringList)) ||
      !optional(alias(value, 'minLength', 'min_length'), integer) ||
      !optional(value.entropy, n => typeof n === 'number' && Number.isFinite(n)) ||
      !optional(value.source, s => s === 'custom' || s === 'builtin') ||
      !optional(value.enabled, enabled => typeof enabled === 'boolean')) return undefined

  const masking = value.masking
  if (masking !== undefined && (!isRecord(masking) || !only(masking, ['placeholder', 'captureGroups', 'capture_groups']) ||
      doubleAlias(masking, 'captureGroups', 'capture_groups') ||
      !optional(masking.placeholder, string) ||
      !optional(alias(masking, 'captureGroups', 'capture_groups'), list => Array.isArray(list) && list.every(integer)))) {
    return undefined
  }
  return {
    id, dataType,
    name: typeof value.name === 'string' ? value.name : '',
    regex: typeof value.regex === 'string' ? value.regex : '',
    placeholder: typeof masking?.placeholder === 'string' ? masking.placeholder : '',
    banlist: stringList(value.banlist) ? [...value.banlist] : [],
  }
}

export function editableRule(rule: Rule): RuleFields | undefined {
  if (rule.source !== 'custom') return undefined
  const fields = readRuleDefinition(rule.definition)
  return fields?.id === rule.rule_id ? fields : undefined
}

export function createDefinition(fields: RuleFields): Rule['definition'] {
  return {
    ruleId: fields.id, name: fields.name, dataType: fields.dataType, regex: fields.regex,
    group: '', keywords: [], validators: [], minLength: 0, entropy: 0,
    masking: { placeholder: fields.placeholder, captureGroups: [] },
    banlist: fields.banlist,
  }
}

export function editDefinition(rule: Rule, fields: RuleFields): Rule['definition'] | undefined {
  const original = editableRule(rule)
  if (!original || original.id !== fields.id) return undefined
  const sameBanlist = original.banlist.length === fields.banlist.length &&
    original.banlist.every((entry, index) => entry === fields.banlist[index])
  if (original.name === fields.name && original.regex === fields.regex &&
      original.dataType === fields.dataType && original.placeholder === fields.placeholder && sameBanlist) return undefined

  const definition = { ...rule.definition }
  // The rule's source and enabled flag are response metadata, separate from the definition update.
  delete definition.source
  delete definition.enabled
  if (original.name !== fields.name) definition.name = fields.name
  if (original.regex !== fields.regex) definition.regex = fields.regex
  if (original.dataType !== fields.dataType) {
    const key = has(definition, 'data_type') ? 'data_type' : 'dataType'
    definition[key] = typeof definition[key] === 'number' ?
      dataTypeOptions.findIndex(option => option.value === fields.dataType) + 1 : fields.dataType
  }
  if (!sameBanlist) definition.banlist = fields.banlist
  if (original.placeholder !== fields.placeholder) {
    const masking = isRecord(definition.masking) ? { ...definition.masking } : {}
    if (fields.placeholder) masking.placeholder = fields.placeholder
    else delete masking.placeholder
    if (Object.keys(masking).length) definition.masking = masking
    else delete definition.masking
  }
  return definition
}
