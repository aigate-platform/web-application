export function formatChatDate(value: string, now = new Date()) {
  const date = new Date(value)
  const yesterday = new Date(now)
  yesterday.setDate(now.getDate() - 1)
  const day = date.toDateString() === now.toDateString() ? 'Сегодня'
    : date.toDateString() === yesterday.toDateString() ? 'Вчера'
    : date.toLocaleDateString('ru-RU', { day: 'numeric', month: 'short',
        year: date.getFullYear() === now.getFullYear() ? undefined : 'numeric' })
  return day + ', ' + date.toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' })
}
