import { api } from '../../../api/client'
import type { components, operations } from '../../../api/generated/schema'

export type Incident = components['schemas']['IncidentSummary']
export type IncidentDetail = components['schemas']['IncidentDetail']
export type InvestigationContext = components['schemas']['InvestigationContext']
export type ServiceChat = components['schemas']['ServiceChat']
const incidentPath = (id: string) => ({ id })
type ListQuery = NonNullable<operations['listIncidents']['parameters']['query']>
export type IncidentFilters = Pick<ListQuery, 'from' | 'to' | 'kind'>

export function listIncidents(filters: IncidentFilters, cursor?: string, signal?: AbortSignal) {
  return api.get('/security/incidents', { params: { query: { ...filters, cursor, limit: 10 } }, signal })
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
