import { Alert, Button } from 'antd'
import { useEffect, useRef } from 'react'
import { useChatGeneration } from '../model/ChatGenerationProvider'
import { useChatMutations } from '../model/useChatMutations'
import { chatPath } from '../model/chatKeys'
import { useNavigate, useParams } from 'react-router'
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
  const store = useChatGeneration()
  const { create } = useChatMutations(currentUserId)
  const navigate = useNavigate()
  const creating = useRef(false)
  useEffect(() => {
    if (unavailable && chatId) store.stop(chatId)
    return () => { creating.current = false }
  }, [store, chatId, unavailable])

  async function createChat() {
    if (creating.current || chatId) return ''
    creating.current = true
    let created
    try {
      created = await create.mutateAsync()
      if (!creating.current || !created.can_write) return ''
    } finally {
      creating.current = false
    }
    void navigate(chatPath(created.chat_id))
    return created.chat_id
  }
  return <section className={styles.page} aria-label="Область чата">
    {chat.isError ? <Alert type="error" showIcon
      title={unavailable ? 'Чат недоступен' : 'Не удалось открыть чат'}
      action={<Button onClick={() => { if (chatId) store.reset(chatId); void chat.refetch() }}>Повторить</Button>} />
      : <ChatConversation currentUserId={currentUserId} chatId={chatId} loadingChat={chat.isLoading}
          createChat={createChat} activeRequestId={chat.data?.active_request_id}
          canWrite={chat.data?.can_write ?? true} />}
  </section>
}
