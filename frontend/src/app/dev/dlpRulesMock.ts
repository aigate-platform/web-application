import { isRecord } from '../../api/errors'
import type { Rule } from '../../features/dlpRules/api/dlpRulesApi'
import { readRuleDefinition, requiredRuleTextErrors, ruleIdError } from '../../features/dlpRules/model/ruleDefinition'

const error = (status: number, code: string) =>
  Response.json({ code, message: 'Синтетический ответ', trace_id: 'mock-dlp-rules' }, { status })

export function createDlpRulesMock() {
  const rules = new Map<string, Rule>([
    ['demo.reference', {
      rule_id: 'demo.reference', source: 'builtin', enabled: true,
      definition: { ruleId: 'demo.reference', name: 'Адрес электронной почты',
        regex: '[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\\.[a-zA-Z]{2,}',
        dataType: 'DATA_TYPE_PERSONAL_DATA', masking: { placeholder: 'EMAIL' } },
    }],
    ['demo.custom', {
      rule_id: 'demo.custom', source: 'custom', enabled: false,
      definition: {
        ruleId: 'demo.custom', name: 'Номер внутренней заявки', regex: 'REQ-([0-9]{6})',
        dataType: 'DATA_TYPE_CUSTOM', banlist: ['REQ-000000'],
        group: 'requests', minLength: 10, keywords: ['REQ-'],
        masking: { placeholder: 'REQUEST_NUMBER', captureGroups: [1] },
      },
    }],
    ['demo.phone', {
      rule_id: 'demo.phone', source: 'builtin', enabled: false,
      definition: { ruleId: 'demo.phone', name: 'Мобильный телефон', regex: '\\+7[ -]?9[0-9]{9}',
        dataType: 'DATA_TYPE_PERSONAL_DATA', masking: { placeholder: 'PHONE' } },
    }],
    ['demo.order', {
      rule_id: 'demo.order', source: 'custom', enabled: true,
      definition: { ruleId: 'demo.order', name: 'Номер заказа клиента', regex: 'ORD-[0-9]{8}',
        dataType: 'DATA_TYPE_CUSTOM', masking: { placeholder: 'ORDER_NUMBER' } },
    }],
    ['demo.employee', {
      rule_id: 'demo.employee', source: 'custom', enabled: true,
      definition: { ruleId: 'demo.employee', name: 'Табельный номер', regex: 'EMP-[0-9]{5}',
        dataType: 'DATA_TYPE_CUSTOM', masking: { placeholder: 'EMPLOYEE_NUMBER' } },
    }],
  ])
  const invalid = () => error(422, 'VALIDATION_ERROR')

  return (method: string | undefined, id: string | undefined, body: unknown) => {
    if (!id && method === 'GET') return Response.json({ items: [...rules.values()] })
    if (!id && method === 'POST') {
      if (!isRecord(body) || Object.keys(body).length !== 1 || !isRecord(body.definition)) return invalid()
      const fields = readRuleDefinition(body.definition)
      if (!fields || ruleIdError(fields.id) || requiredRuleTextErrors(fields).length ||
          'source' in body.definition || 'enabled' in body.definition) return invalid()
      if (rules.has(fields.id)) return error(409, 'STATE_CONFLICT')
      const rule: Rule = { rule_id: fields.id, source: 'custom', enabled: true, definition: body.definition }
      rules.set(rule.rule_id, rule)
      return Response.json(rule, { status: 201 })
    }
    if (!id || (method !== 'PATCH' && method !== 'DELETE')) return new Response(null, { status: 405 })
    const rule = rules.get(id)
    if (!rule) return error(404, 'NOT_FOUND')
    if (method === 'DELETE') {
      if (rule.source !== 'custom') return error(403, 'FORBIDDEN')
      rules.delete(id)
      return new Response(null, { status: 204 })
    }
    if (!isRecord(body) || !Object.keys(body).length ||
        Object.keys(body).some(key => key !== 'enabled' && key !== 'definition') ||
        ('enabled' in body && typeof body.enabled !== 'boolean')) return invalid()
    let updated = rule
    if ('definition' in body) {
      if (rule.source !== 'custom') return error(403, 'FORBIDDEN')
      if (!isRecord(body.definition) || 'source' in body.definition || 'enabled' in body.definition) return invalid()
      const fields = readRuleDefinition(body.definition)
      if (!fields || fields.id !== id || requiredRuleTextErrors(fields).length) return invalid()
      updated = { ...updated, definition: body.definition }
    }
    if (typeof body.enabled === 'boolean') updated = { ...updated, enabled: body.enabled }
    rules.set(id, updated)
    return Response.json(updated)
  }
}
