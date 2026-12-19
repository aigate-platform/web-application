const date = new Intl.DateTimeFormat('ru-RU', {
  timeZone: 'UTC', year: 'numeric', month: '2-digit', day: '2-digit',
})
const time = new Intl.DateTimeFormat('ru-RU', {
  timeZone: 'UTC', hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23',
})

export function formatUtcDateTime(value: string) {
  const timestamp = new Date(value)
  return { date: date.format(timestamp), time: time.format(timestamp) }
}
