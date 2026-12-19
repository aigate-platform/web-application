import type { Message } from '../api/chatsApi'
import { ApiError } from '../../../api/errors'

export function accessLost(error: unknown) {
  return error instanceof ApiError && [401, 403, 404].includes(error.status ?? 0)
}

export function serviceAccessLost(error: unknown) {
  return accessLost(error) || (error instanceof ApiError && error.status === 410)
}

// Pages arrive newest first. The server already orders each page chronologically.
export function orderedMessages(pages: readonly { items: Message[] }[]) {
  const unique = new Map<string, Message>()
  for (const page of [...pages].reverse()) {
    for (const item of page.items) unique.set(item.message_id, item)
  }
  return [...unique.values()]
}

export function includePrompt(messages: Message[], prompt: Message) {
  if (messages.some(row => row.message_id === prompt.message_id)) return messages
  const answer = messages.findIndex(row => row.role === 'assistant' && row.request_id === prompt.request_id)
  if (answer < 0) return [...messages, prompt]
  return [...messages.slice(0, answer), prompt, ...messages.slice(answer)]
}

export function sourceHref(href: string) {
  if (!/^\/(?!\/)/.test(href) || /[\\\u0000-\u001f]/.test(href)) return
  try {
    const url = new URL(href, 'https://ui.invalid')
    const path = decodeURIComponent(url.pathname)
    if (url.origin !== 'https://ui.invalid' || path.startsWith('//')) return
    if (/[\\%\u0000-\u001f]/.test(path) || path.split('/').some(part => part === '..' || part === '.')) return
    if (/^\/internal(?:[\/;]|$)/i.test(path)) return
    return href
  } catch {
    return
  }
}

export function authorName(message: Message, user?: string) {
  if (message.role === 'assistant') return 'ИИ Шлюз'
  const author = message.author
  if (author?.deleted) return 'Удалённый пользователь'
  if (user !== undefined && author?.user_id === user) return 'Вы'
  return author?.display_name || 'Пользователь'
}
