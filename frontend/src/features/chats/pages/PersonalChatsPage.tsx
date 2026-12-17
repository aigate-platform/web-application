import { Alert, Button, Spin } from 'antd'
import { ApiError } from '../../../api/errors'
import { ChatEmptyState } from '../components/ChatEmptyState'
import type { useChat } from '../model/useChat'
import styles from './PersonalChatsPage.module.css'

export function PersonalChatsPage({ chat, welcome }: {
  chat: ReturnType<typeof useChat>
  welcome: boolean
}) {
  const unavailable = chat.error instanceof ApiError && [403, 404].includes(chat.error.status ?? 0)
  return <section className={styles.page} aria-label="Область чата">
    {chat.isError ? <Alert type="error" showIcon
      title={unavailable ? 'Чат недоступен' : 'Не удалось открыть чат'}
      action={<Button onClick={() => chat.refetch()}>Повторить</Button>} />
      : chat.isLoading ? <Spin /> : welcome ? <ChatEmptyState /> : null}
  </section>
}
