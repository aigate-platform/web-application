import type { AdminSettings, AdminSettingsPatch } from '../api/adminSettingsApi'

type Retention = AdminSettings['retention']

export type SettingsForm = Omit<AdminSettings, 'compression' | 'file_limits' | 'retention'> & {
  compression: Pick<AdminSettings['compression'], 'enabled' | 'mode'>
  file_limits: { max_file_bytes: string, max_user_bytes: string, max_attachments: number }
  retention: Record<keyof Retention, string>
}

export const fileFields = {
  max_file_bytes: 'Максимальный размер файла',
  max_user_bytes: 'Объём личной библиотеки',
  max_attachments: 'Вложения на сообщение',
} satisfies Record<keyof AdminSettings['file_limits'], string>

export const retentionFields = {
  chat_retention_seconds: 'Удалённые чаты',
  incident_retention_seconds: 'Инциденты ИБ',
  audit_retention_seconds: 'Журнал аудита',
  sent_context_retention_seconds: 'Отправленный контекст',
} satisfies Record<keyof Retention, string>

export const megabyte = 1_000_000
export const gigabyte = 1_000_000_000
export const day = 86_400

const retentionKeys = Object.keys(retentionFields) as (keyof Retention)[]

export const compressionModes = {
  gentle: 'Щадящий (0,9)',
  medium: 'Средний (0,8)',
  strong: 'Сильный (0,7)',
} satisfies Record<AdminSettings['compression']['mode'], string>

export const cavemanModes = {
  off: 'Выключен',
  lite: 'Лёгкий',
  medium: 'Средний',
  strong: 'Сильный',
} satisfies Record<AdminSettings['caveman_mode'], string>

export function positiveInteger(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= 1
}

export function validThresholds(value: unknown): value is number[] {
  return Array.isArray(value) && value.every(n => positiveInteger(n) && n <= 100)
    && new Set(value).size === value.length
}

export function displayUnits(value: number, scale: number): string {
  const base = BigInt(value)
  const divisor = BigInt(scale)
  const precision = 1_000_000_000_000n
  const fraction = ((base % divisor) * precision / divisor).toString().padStart(12, '0').replace(/0+$/, '')
  return fraction ? `${base / divisor},${fraction}` : String(base / divisor)
}

export function readUnits(value: unknown, scale: number, original: number): number | undefined {
  if (typeof value !== 'string') return undefined
  const input = value.trim().replace('.', ',')
  if (input === displayUnits(original, scale)) return original
  if (!/^(?:\d+(?:,\d*)?|,\d+)$/.test(input)) return undefined
  const [whole = '', fraction = ''] = input.split(',')
  const divisor = 10n ** BigInt(fraction.length)
  const scaled = BigInt(whole + fraction) * BigInt(scale)
  // Fractional days can repeat in decimal notation. Round edits to the nearest second.
  if (scale !== day && scaled % divisor !== 0n) return undefined
  const result = Number((scaled + divisor / 2n) / divisor)
  return Number.isSafeInteger(result) && result > 0 ? result : undefined
}

export function retentionError(value: unknown, original: number): string | undefined {
  if (typeof value !== 'string' || !value.trim()) return 'Укажите срок хранения'
  if (readUnits(value, day, original) === undefined) return 'Введите допустимый срок хранения'
}

const durationUnits = ([
  [day, 'day'], [3_600, 'hour'], [60, 'minute'], [1, 'second'],
] as const).map(([seconds, unit]) => [seconds,
  new Intl.NumberFormat('ru-RU', { style: 'unit', unit, unitDisplay: 'long' })] as const)

export function retentionHint(value: unknown, original: number): string | undefined {
  if (typeof value !== 'string' || !/[.,]\d*[1-9]\d*$/.test(value.trim())) return undefined
  const seconds = readUnits(value, day, original)
  if (seconds === undefined) return undefined
  let remaining = seconds
  const parts: string[] = []
  for (const [unitSeconds, format] of durationUnits) {
    const count = Math.floor(remaining / unitSeconds)
    if (count) parts.push(format.format(count))
    remaining %= unitSeconds
  }
  return parts.join(' ')
}

export function fileSizeError(value: unknown, scale: number, original: number): string | undefined {
  if (readUnits(value, scale, original) !== undefined) return undefined
  const input = typeof value === 'string' ? value.trim() : ''
  if (!input) return 'Укажите размер'
  if (!/^-?(?:\d+(?:[.,]\d*)?|[.,]\d+)$/.test(input)) return 'Введите число'
  if (input.startsWith('-') || !/[1-9]/.test(input)) return 'Размер должен быть больше нуля'
  if (Number(input.replace(',', '.')) * scale > Number.MAX_SAFE_INTEGER) return 'Введите меньший размер'
  return 'Уменьшите число знаков после запятой'
}

export function toForm(settings: AdminSettings): SettingsForm {
  const retention = {} as SettingsForm['retention']
  for (const key of retentionKeys) retention[key] = displayUnits(settings.retention[key], day)
  return {
    ...settings,
    file_limits: {
      max_file_bytes: displayUnits(settings.file_limits.max_file_bytes, megabyte),
      max_user_bytes: displayUnits(settings.file_limits.max_user_bytes, gigabyte),
      max_attachments: settings.file_limits.max_attachments,
    },
    retention,
  }
}

function changed<T extends object>(original: T, current: T) {
  return (Object.keys(original) as (keyof T)[]).some(key => original[key] !== current[key])
}

export function settingsPatch(original: AdminSettings, values: SettingsForm): AdminSettingsPatch | undefined {
  const maxFile = readUnits(values.file_limits.max_file_bytes, megabyte, original.file_limits.max_file_bytes)
  const maxUser = readUnits(values.file_limits.max_user_bytes, gigabyte, original.file_limits.max_user_bytes)
  const maxAttachments = values.file_limits.max_attachments
  const thresholds = values.quota_warning_percentages
  if (maxFile === undefined || maxUser === undefined || !positiveInteger(maxAttachments) ||
      !validThresholds(thresholds)) return undefined
  const fileLimits = { max_file_bytes: maxFile, max_user_bytes: maxUser, max_attachments: maxAttachments }
  const retention = { ...original.retention }
  for (const key of retentionKeys) {
    const seconds = readUnits(values.retention[key], day, original.retention[key])
    if (seconds === undefined) return undefined
    retention[key] = seconds
  }
  return {
    ...(original.system_prompt !== values.system_prompt && { system_prompt: values.system_prompt }),
    ...(original.caveman_mode !== values.caveman_mode && { caveman_mode: values.caveman_mode }),
    ...(changed(original.file_limits, fileLimits) && { file_limits: fileLimits }),
    ...(changed(original.retention, retention) && { retention }),
    ...((original.compression.enabled !== values.compression.enabled ||
      original.compression.mode !== values.compression.mode) && {
      compression: { ...original.compression, enabled: values.compression.enabled, mode: values.compression.mode },
    }),
    ...((original.quota_warning_percentages.length !== thresholds.length ||
      thresholds.some((value, i) => original.quota_warning_percentages[i] !== value)) && {
      quota_warning_percentages: thresholds,
    }),
  }
}
