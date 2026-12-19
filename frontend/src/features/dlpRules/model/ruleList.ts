import type { Rule } from '../api/dlpRulesApi'

export function ruleName(rule: Rule) {
  const name = rule.definition.name
  return typeof name === 'string' && name.trim() ? name : 'Без названия'
}

export function ruleMatches(rule: Rule, search: string) {
  const text = search.trim().toLocaleLowerCase('ru')
  return ruleName(rule).toLocaleLowerCase('ru').includes(text) || rule.rule_id.toLowerCase().includes(text)
}

export function ruleType(rule: Rule) {
  if (rule.source === 'builtin') return 'Встроенное'
  if (rule.source === 'custom') return 'Пользовательское'
  return 'Неизвестный тип'
}
