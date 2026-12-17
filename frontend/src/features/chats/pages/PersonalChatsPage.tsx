import { Alert, Button } from 'antd'
import { useParams } from 'react-router'
import { accessLost } from '../lib/messageHistory'
import { ChatConversation } from '../components/ChatConversation'
import type { useChat } from '../model/useChat'
import styles from './PersonalChatsPage.module.css'

export function PersonalChatsPage({ chat, currentUserId }: {
  chat: ReturnType<typeof useChat>
  currentUserId: string
}) {
  const { chatId } = useParams()
  const unavailable = accessLost(chat.error)
  return <section className={styles.page} aria-label="Область чата">
    {chat.isError ? <Alert type="error" showIcon
      title={unavailable ? 'Чат недоступен' : 'Не удалось открыть чат'}
      action={<Button onClick={() => chat.refetch()}>Повторить</Button>} />
      : <ChatConversation currentUserId={currentUserId} chatId={chatId} loadingChat={chat.isLoading}
          canWrite={chat.data?.can_write ?? true} />}
  </section>
}
