import { api } from '../../../api/client'
import type { components } from '../../../api/generated/schema'

export type AdminSettings = components['schemas']['AdminSettings']
export type AdminSettingsPatch = components['schemas']['AdminSettingsPatch']

export const adminSettingsApi = {
  get: (signal?: AbortSignal) => api.get('/admin/settings', { signal }),
  update: (body: AdminSettingsPatch) => api.patch('/admin/settings', { body }),
}
