import { api } from '../../../api/client'
import type { components } from '../../../api/generated/schema'

export type Rule = components['schemas']['Rule']
export type RuleCreate = components['schemas']['RuleCreate']
export type RulePatch = components['schemas']['RulePatch']

const rulePath = (id: string) => ({ path: { id } })

export const dlpRulesApi = {
  list: (signal?: AbortSignal) => api.get('/admin/dlp/rules', { signal }),
  create: (body: RuleCreate) => api.post('/admin/dlp/rules', { body }),
  update: (id: string, body: RulePatch) =>
    api.patch('/admin/dlp/rules/{id}', { params: rulePath(id), body }),
  remove: (id: string) => api.delete('/admin/dlp/rules/{id}', { params: rulePath(id) }),
}
