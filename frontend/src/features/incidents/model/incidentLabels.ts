import type { Incident } from '../api/incidentsApi'

export const incidentUserName = (item: Incident) => item.user_display_name?.trim() || item.user_id
export const incidentModelName = (item: Incident) => item.model_display_name?.trim() || item.model_id || '—'

export const kinds: Record<Incident['kind'], string> = {
  masking: 'Маскирование',
  technical_error: 'Техническая ошибка',
}

export const delivery: Record<Incident['delivery'], string> = {
  not_sent: 'Не отправлен',
  attempted_unknown: 'Результат неизвестен',
  provider_responded: 'Ответ получен',
}
