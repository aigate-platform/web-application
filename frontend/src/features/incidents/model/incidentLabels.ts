import type { Incident } from '../api/incidentsApi'

export const kinds: Record<Incident['kind'], string> = {
  masking: 'Маскирование',
  technical_error: 'Техническая ошибка',
}

export const delivery: Record<Incident['delivery'], string> = {
  not_sent: 'Не отправлен',
  attempted_unknown: 'Результат неизвестен',
  provider_responded: 'Ответ получен',
}
