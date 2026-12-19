import { isRecord } from '../../api/errors'
import type { AdminSettings } from '../../features/adminSettings/api/adminSettingsApi'
import {
  cavemanModes, compressionModes, fileFields, positiveInteger, retentionFields, validThresholds,
} from '../../features/adminSettings/model/settingsForm'
import { mockFileSettings } from './filesMock'

function validNumbers(value: unknown, fields: Record<string, string>) {
  return isRecord(value) && Object.keys(value).length === Object.keys(fields).length
    && Object.keys(fields).every(key => positiveInteger(value[key]))
}

function validCompression(value: unknown) {
  return isRecord(value) && typeof value.enabled === 'boolean' &&
    typeof value.mode === 'string' && Object.hasOwn(compressionModes, value.mode) &&
    Object.keys(value).every(key => ['enabled', 'mode', 'parameters'].includes(key)) &&
    (!Object.hasOwn(value, 'parameters') || (isRecord(value.parameters) && !Object.keys(value.parameters).length))
}

const validators = {
  system_prompt: (value: unknown) => typeof value === 'string',
  compression: validCompression,
  caveman_mode: (value: unknown) => typeof value === 'string' && Object.hasOwn(cavemanModes, value),
  file_limits: (value: unknown) => validNumbers(value, fileFields),
  retention: (value: unknown) => validNumbers(value, retentionFields),
  quota_warning_percentages: validThresholds,
} satisfies Record<keyof AdminSettings, (value: unknown) => boolean>

export function createAdminSettingsMock() {
  const clientSettings = { ...mockFileSettings }
  let settings: AdminSettings = {
    system_prompt: 'Ты — помощник AI-шлюза. Отвечай на вопрос пользователя на языке запроса.',
    compression: { enabled: true, mode: 'gentle' },
    caveman_mode: 'lite',
    file_limits: clientSettings.file_limits,
    retention: {
      chat_retention_seconds: 30 * 86_400,
      incident_retention_seconds: 90 * 86_400,
      audit_retention_seconds: 180 * 86_400,
      sent_context_retention_seconds: 90 * 86_400,
    },
    quota_warning_percentages: [20, 10],
  }

  function handle(method: string | undefined, body: unknown) {
    if (method === 'GET') return Response.json(settings)
    if (method !== 'PATCH') return new Response(null, { status: 405 })
    if (!isRecord(body) || !Object.keys(body).length || !Object.entries(body).every(([key, value]) =>
      Object.hasOwn(validators, key) && validators[key as keyof AdminSettings](value))) {
      return Response.json({ code: 'VALIDATION_ERROR', message: 'Некорректные настройки.',
        trace_id: 'mock-admin-settings' }, { status: 422 })
    }
    settings = { ...settings, ...body }
    clientSettings.file_limits = settings.file_limits
    return Response.json(settings)
  }

  return { handle, clientSettings }
}
