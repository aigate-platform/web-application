const time = new Intl.DateTimeFormat('ru-RU', { hour: '2-digit', minute: '2-digit' })

export function formatMessageTime(value: string) {
  return time.format(new Date(value))
}
