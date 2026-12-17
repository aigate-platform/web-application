import type { Session } from '../api/authApi'

type Account = Session['account']

export const roleLabels = {
  user: 'пользователь',
  moderator: 'модератор',
  administrator: 'администратор',
} satisfies Record<Account['role'], string>

export const statusLabels = {
  active: 'Активна',
  blocked: 'Заблокирована',
  deleted: 'Удалена',
} satisfies Record<Account['status'], string>

export function initials(name: string) {
  return name.trim().split(/\s+/).slice(0, 2)
    .map(word => Array.from(word)[0]).join('').toLocaleUpperCase('ru-RU')
}
