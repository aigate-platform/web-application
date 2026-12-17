import { ApiError } from '../../../api/errors'

export function passwordMessage(error: unknown) {
  if (error instanceof ApiError) {
    if (error.dto?.code === 'INVALID_CREDENTIALS') return 'Неверный текущий пароль.'
    if (error.status === 422) return 'Проверьте текущий пароль и требования к новому паролю.'
  }
  return authMessage(error)
}

export function authMessage(error: unknown) {
  if (error instanceof ApiError) {
    if (error.kind === 'timeout') return 'Время ожидания истекло. Проверьте соединение.'
    if (error.kind === 'network') return 'Не удалось связаться с сервером.'
    if (error.status === 429) return 'Слишком много попыток. Попробуйте позже.'
    if (error.status === 403) return 'Доступ запрещён. Обратитесь к администратору.'
    if (error.status === 401) return 'Неверный логин или пароль.'
    if (error.status === 422 || error.status === 400) return 'Проверьте введённые данные.'
  }
  return 'Не удалось выполнить запрос. Попробуйте позже.'
}
