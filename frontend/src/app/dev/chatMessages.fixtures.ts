import type { Chat, Message } from '../../features/chats/api/chatsApi'

const samples = [
  ['Подготовь сообщение о переносе нашей встречи.', 'Добрый день!\n\nПредлагаю перенести нашу встречу на четверг, 15:00. Подскажите, пожалуйста, удобно ли вам это время?'],
  ['Обсудили перенос встречи и проектную заметку', 'Записал итоги обсуждения.'],
  ['Проектная заметка для обсуждения', 'Команда, добрый день!\n\nПожалуйста, проверьте план работ и оставьте комментарии до четверга.'],
  ['С чего начать презентацию?', 'Начните с цели проекта и короткого примера задачи пользователя.'],
  ['Приведи пример разметки', '<b>Заголовок</b>\n\n<img src=x onerror="alert(1)">'],
  ['Проверь перенос длинной строки', 'Текст без пробелов:\n' + 'пример'.repeat(100)],
]

export function seedMessages(chat: Chat, user: string, index: number): Message[] {
  const count = index === 1 ? 65 : index === 4 ? 25 : 2
  return Array.from({ length: count }, (_, i) => {
    const assistant = i % 2 === 1
    const id = chat.chat_id
    const source = { kind: 'message' as const, source_id: id + '-0', version: '1',
      label: 'Исходная заметка', href: '/chats/' + id }
    return {
      message_id: id + '-' + i, chat_id: id, request_id: id + '-req-' + Math.floor(i / 2),
      role: assistant ? 'assistant' : 'user',
      text: samples[index]?.[i] ?? (assistant ? 'Результат обсуждения №' : 'Вопрос №') + (i + 1),
      author: assistant ? null : { user_id: user, display_name: 'Анна Орлова', deleted: false },
      model_id: assistant ? 'local-llm-8b' : null,
      created_at: new Date(Date.parse(chat.updated_at) - (count - i - 1) * 60000).toISOString(),
      file_ids: [],
      sources: index === 2 && assistant ? [source, { ...source, kind: 'file', source_id: 'plan',
        label: 'План работ', href: '/files' }] : [],
      warnings: index === 3 && assistant ? [{ code: 'RAG_SKIPPED', message: 'Поиск по дополнительным источникам временно недоступен.' }] : [],
    }
  })
}
