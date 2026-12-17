import { useLayoutEffect, useMemo, useState, type ReactNode } from 'react'
import { Alert, Button, Spin, theme } from 'antd'
import { accessLost, orderedMessages } from '../lib/messageHistory'
import { useChatMessages } from '../model/useChatMessages'
import { GenerationFeedback } from './GenerationFeedback'
import { useSendMessage, type SendOptions } from '../model/useSendMessage'
import { useChatGeneration } from '../model/ChatGenerationProvider'
import { available } from '../lib/generation'
import { ChatEmptyState } from './ChatEmptyState'
import { MessageComposer } from './MessageComposer'
import { MessageList } from './MessageList'
import styles from './ChatConversation.module.css'

interface ChatConversationProps extends SendOptions {
  fileControl?: ReactNode
  skillControl?: ReactNode
}

export function ChatConversation(props: ChatConversationProps) {
  return <Conversation key={JSON.stringify([props.currentUserId, props.chatId])} {...props} />
}

function Conversation(props: ChatConversationProps) {
  const store = useChatGeneration()
  const id = props.chatId ?? ''
  const blocked = store.job(id)?.phase === 'denied'
  if (blocked) return <Alert showIcon type="error" title="Чат недоступен"
    action={<Button onClick={() => store.reset(id)}>Повторить</Button>} />

  return <History {...props} onDenied={() => store.stop(id)} />
}

function History(props: ChatConversationProps & { onDenied: () => void }) {
  const { currentUserId, chatId, canWrite, loadingChat, onDenied } = props
  const send = useSendMessage(props)
  const { job, id, models, writable, store } = send
  const [draft, setDraft] = useState<{ text: string }>()
  const { token } = theme.useToken()
  const query = useChatMessages(currentUserId, loadingChat ? undefined : chatId)
  const denied = accessLost(query.error)
  useLayoutEffect(() => {
    // Unmount the observer on denial so gcTime: 0 drops every page.
    if (denied) onDenied()
  }, [denied, onDenied])
  const messages = useMemo(() => orderedMessages(query.data?.pages ?? []), [query.data])
  if (denied) return null
  const body = job?.attempt?.body
  const repeat = writable && job?.phase === 'uncertain' ? () => void store.reconcile(id, writable) :
    writable && job?.phase === 'failed' && body && !models.isError && available(models.data, body.model)
      ? () => void store.send(id, body, writable) : undefined
  const feedback = job && <GenerationFeedback job={job} repeat={repeat}
    check={job.phase === 'busy' ? () => void store.checkBusy(id) : undefined}
    edit={writable && job.phase === 'failed' && body ? () => setDraft({ text: body.text }) : undefined} />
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
  } else if (messages.length || query.hasNextPage || job) {
    content = <MessageList messages={messages} user={currentUserId} catalog={models.data}
      feedback={feedback} afterId={job?.messageId} submittedId={job?.attempt && job.messageId}>
      {query.isError ? retry : query.hasNextPage &&
        <Button type="link" style={{ color: token.colorPrimary }} loading={query.isFetchingNextPage} disabled={query.isFetching}
          onClick={() => query.fetchNextPage()}>Загрузить предыдущие сообщения</Button>}
    </MessageList>
  }
  return <div className={styles.conversation}>
    {content}
    <MessageComposer canWrite={canWrite} loadingChat={loadingChat} send={send} draft={draft}
      fileControl={props.fileControl} skillControl={props.skillControl} />
  </div>
}
