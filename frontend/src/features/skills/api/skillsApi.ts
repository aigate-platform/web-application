import { api } from '../../../api/client'
import type { components, operations } from '../../../api/generated/schema'
import { FILE_PAGE_SIZE } from '../../files/model/filePages'

export type Skill = components['schemas']['Skill']
export type SkillInput = components['schemas']['SkillInput']
export type SkillPatch = operations['updateSkill']['requestBody']['content']['application/json']
export type SkillChoice = Pick<Skill, 'skill_id' | 'name'>

const params = (id: string) => ({ path: { id } })

export const skillsApi = {
  list: (cursor?: string, signal?: AbortSignal) =>
    api.get('/skills', { params: { query: { cursor, limit: FILE_PAGE_SIZE } }, signal }),
  info: (id: string, signal?: AbortSignal) =>
    api.get('/skills/{id}', { params: params(id), signal }),
  create: (body: SkillInput) => api.post('/skills', { body }),
  update: (id: string, body: SkillPatch) => api.patch('/skills/{id}', { params: params(id), body }),
  remove: (id: string) => api.delete('/skills/{id}', { params: params(id) }),
}
