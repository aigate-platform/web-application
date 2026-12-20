import { api } from '../../../api/client'
import { ApiError, isRecord } from '../../../api/errors'
import type { components, operations } from '../../../api/generated/schema'

export type Incident = components['schemas']['IncidentSummary']
export type IncidentDetail = components['schemas']['IncidentDetail']
export type IncidentFilterOptions = components['schemas']['IncidentFilterOptions']
export type InvestigationContext = components['schemas']['InvestigationContext']
export type ServiceChat = components['schemas']['ServiceChat']
const incidentPath = (id: string) => ({ id })
type ListQuery = NonNullable<operations['listIncidents']['parameters']['query']>
export type IncidentFilters = Pick<ListQuery, 'from' | 'to' | 'kind' | 'user_id' | 'model_id' | 'rule_id'>

export function listIncidents(filters: IncidentFilters, cursor?: string, signal?: AbortSignal) {
  return api.get('/security/incidents', { params: { query: { ...filters, cursor, limit: 10 } }, signal })
}

export async function getIncidentFilterOptions(signal?: AbortSignal) {
  const options = await api.get('/security/incidents/filter-options', { signal })
  if (!isRecord(options) ||
      !Array.isArray(options.users) || !options.users.every(item => isRecord(item) &&
        typeof item.user_id === 'string' && (item.display_name === null || typeof item.display_name === 'string')) ||
      !Array.isArray(options.models) || !options.models.every(item => isRecord(item) &&
        typeof item.model_id === 'string' && (item.display_name === null || typeof item.display_name === 'string')) ||
      !Array.isArray(options.rules) || !options.rules.every(item => isRecord(item) && typeof item.rule_id === 'string')) {
    throw new ApiError('invalid-response', 200)
  }
  return options
}

export function getIncident(id: string, signal?: AbortSignal) {
  return api.get('/security/incidents/{id}', { params: { path: incidentPath(id) }, signal })
}

export function getIncidentChat(id: string, signal?: AbortSignal) {
  return api.get('/security/incidents/{id}/chat', { params: { path: incidentPath(id) }, signal })
}

export function getIncidentMessages(id: string, cursor?: string, signal?: AbortSignal) {
  return api.get('/security/incidents/{id}/messages', { params: { path: incidentPath(id), query: { cursor, limit: 20 } }, signal })
}

export function getIncidentContext(id: string, cursor?: string, signal?: AbortSignal) {
  return api.get('/security/incidents/{id}/context', { params: { path: incidentPath(id), query: { cursor, limit: 20 } }, signal })
}

export function getIncidentFiles(id: string, { cursor, limit = 20, signal }: {
  cursor?: string, limit?: number, signal?: AbortSignal,
} = {}) {
  return api.get('/security/incidents/{id}/files', { params: { path: incidentPath(id), query: { cursor, limit } }, signal })
}

export function previewIncidentFile(id: string, file_id: string, signal?: AbortSignal) {
  return api.get('/security/incidents/{id}/files/{file_id}/preview', { params: { path: { id, file_id } }, signal })
}

export function downloadIncidentFile(id: string, file_id: string, signal?: AbortSignal) {
  return api.get('/security/incidents/{id}/files/{file_id}/download', { params: { path: { id, file_id } }, signal })
}
