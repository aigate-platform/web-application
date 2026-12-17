import { useLayoutEffect, useMemo, useState } from 'react'
import { Alert, Button, Spin, theme } from 'antd'
import { accessLost, orderedMessages } from '../lib/messageHistory'
import { useChatMessages } from '../model/useChatMessages'
import { ChatEmptyState } from './ChatEmptyState'
import { MessageComposer } from './MessageComposer'
import { MessageList } from './MessageList'
import styles from './ChatConversation.module.css'

interface ChatConversationProps {
  chatId?: string
  loadingChat?: boolean
  currentUserId: string
  canWrite: boolean
}

export function ChatConversation(props: ChatConversationProps) {
  return <Conversation key={JSON.stringify([props.currentUserId, props.chatId])} {...props} />
}

function Conversation(props: ChatConversationProps) {
  const [blocked, setBlocked] = useState(false)
  if (blocked) return <Alert showIcon type="error" title="Чат недоступен"
    action={<Button onClick={() => setBlocked(false)}>Повторить</Button>} />

  return <History {...props} onDenied={() => setBlocked(true)} />
}

function History({ currentUserId, chatId, canWrite, loadingChat, onDenied }: ChatConversationProps & { onDenied: () => void }) {
  const { token } = theme.useToken()
  const query = useChatMessages(currentUserId, loadingChat ? undefined : chatId)
  const denied = accessLost(query.error)
  useLayoutEffect(() => {
    // Unmount the observer on denial so gcTime: 0 drops every page.
    if (denied) onDenied()
  }, [denied, onDenied])
  const messages = useMemo(() => orderedMessages(query.data?.pages ?? []), [query.data])
  if (denied) return null
  const retry = <Alert type="error" showIcon title="Не удалось загрузить сообщения"
    action={<Button loading={query.isFetching} onClick={() => query.isFetchNextPageError
      ? query.fetchNextPage() : query.refetch()}>Повторить</Button>} />

  let content = <div className={styles.center}><ChatEmptyState /></div>
  if (loadingChat || (chatId && (query.isPending || !query.isFetchedAfterMount))) {
    content = <div className={styles.center}>
      <Spin delay={175} style={{ color: token.colorPrimary }} aria-label="Загрузка переписки" />
    </div>
  } else if (query.isError && !messages.length) {
    content = <div className={styles.center}>{retry}</div>
  } else if (messages.length || query.hasNextPage) {
    content = <MessageList messages={messages} user={currentUserId}>
      {query.isError ? retry : query.hasNextPage &&
        <Button type="link" style={{ color: token.colorPrimary }} loading={query.isFetchingNextPage} disabled={query.isFetching}
          onClick={() => query.fetchNextPage()}>Загрузить предыдущие сообщения</Button>}
    </MessageList>
  }
  return <div className={styles.conversation}>
    {content}
    <MessageComposer canWrite={canWrite} loadingChat={loadingChat} />
  </div>
}
