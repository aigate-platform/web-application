import type { Catalog, Choice, Failure, RequestState } from '../api/chatsApi'
import { ApiError } from '../../../api/errors'

export function available(models?: Catalog, choice?: Choice) {
  if (!models || !choice) return false
  return choice.mode === 'auto' ? models.auto_available :
    models.items.some(item => item.model_id === choice.model_id && item.available)
}

export function modelName(models: Catalog | undefined, id: string) {
  return models?.items.find(model => model.model_id === id)?.display_name ?? id
}

export const stages: Record<Exclude<RequestState['status'], 'completed' | 'failed'>, string> = {
  queued: 'Ожидание обработки…',
  preparing: 'Подготовка запроса…',
  extracting: 'Обработка вложений…',
  retrieving: 'Поиск материалов…',
  compressing: 'Подготовка контекста…',
  masking: 'Обработка запроса…',
  checking_quota: 'Проверка лимита…',
  generating: 'Генерация ответа…',
  restoring: 'Подготовка ответа…',
}

const descriptions: Record<string, string> = {
  QUOTA_EXCEEDED: 'Недостаточно токенов. Проверьте остаток или выберите другую модель.',
  NO_ELIGIBLE_MODEL: 'Нет доступной модели для этого запроса. Проверьте выбор модели.',
  MODEL_UNAVAILABLE: 'Модель недоступна. Выберите другую модель.',
  CONFIG_CHANGED: 'Настройки модели изменились. Проверьте выбор модели.',
  FILE_EXTRACTION_FAILED: 'Не удалось обработать вложение. Замените или удалите его.',
  ATTACHMENT_LIMIT: 'Уменьшите количество вложений.',
  UNSUPPORTED_FILE: 'Замените файл на поддерживаемый формат.',
  CONTEXT_LIMIT_EXCEEDED: 'Превышен размер контекста. Сократите запрос или выберите другую модель.',
  PROVIDER_ERROR: 'Не удалось получить ответ от модели.',
  DEADLINE_EXCEEDED: 'Время выполнения запроса истекло.',
  DLP_UNAVAILABLE: 'Сервис проверки данных временно недоступен.',
  DLP_INVALID_RESULT: 'Проверка данных не завершена.',
  RATE_LIMITED: 'Слишком много запросов. Повторите позже.',
  CHAT_BUSY: 'В чате уже выполняется запрос.',
  IDEMPOTENCY_CONFLICT: 'Содержимое отправки изменилось. Проверьте историю чата.',
}

export function failureText(error: Failure) {
  if (Object.hasOwn(descriptions, error.code)) return descriptions[error.code]
  if (error.code.startsWith('DLP_')) return 'Не удалось проверить данные.'
  return error.message || 'Не удалось обработать запрос.'
}

export function uncertain(error: unknown) {
  return !(error instanceof ApiError) || ['timeout', 'network', 'aborted', 'invalid-response'].includes(error.kind)
    || (error.status ?? 0) >= 500 || error.status === 408
}
