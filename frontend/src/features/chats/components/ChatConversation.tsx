import { UploadOutlined } from '@ant-design/icons'
import { fileDropHandlers } from '../../files/lib/fileDrop'
import { useLayoutEffect, useMemo, useState, type ReactNode } from 'react'
import { LoadError } from '../../../app/components/LoadError'
import { Button, Spin, theme } from 'antd'
import { accessLost, includePrompt, orderedMessages } from '../lib/messageHistory'
import { completedAnswer, useChatMessages } from '../model/useChatMessages'
import { GenerationFeedback } from './GenerationFeedback'
import { useSendMessage, type SendOptions } from '../model/useSendMessage'
import { useChatGeneration } from '../model/ChatGenerationProvider'
import { available, progressAnchor } from '../lib/generation'
import { ChatEmptyState } from './ChatEmptyState'
import { MessageComposer } from './MessageComposer'
import { MessageList } from './MessageList'
import styles from './ChatConversation.module.css'

interface ChatConversationProps extends SendOptions {
  onBack?: () => void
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
  if (blocked) return <LoadError denied title="Чат недоступен" back={props.onBack}
    description="Чат удалён или у вас нет доступа к нему." />

  return <History {...props} onDenied={() => store.stop(id)} />
}

function History(props: ChatConversationProps & { onDenied: () => void }) {
  const { currentUserId, chatId, canWrite, loadingChat, onDenied } = props
  const send = useSendMessage(props)
  const [dragging, setDragging] = useState(false)
  const canDrop = !!send.limits && send.writable && !send.busy
  const { job, id, models, writable, store } = send
  const [draft, setDraft] = useState<{ text: string }>()
  const { token } = theme.useToken()
  const query = useChatMessages(currentUserId, loadingChat ? undefined : chatId)
  const denied = accessLost(query.error)
  useLayoutEffect(() => {
    // Unmount the observer on denial so gcTime: 0 drops every page.
    if (denied) onDenied()
  }, [denied, onDenied])
  const messages = useMemo(() => {
    const history = orderedMessages(query.data?.pages ?? [])
    const answer = job?.result && completedAnswer(job.result)
    if (answer && !history.some(row => row.message_id === answer.message_id)) history.push(answer)
    return job?.prompt ? includePrompt(history, job.prompt) : history
  }, [query.data, job?.prompt, job?.result])
  if (denied) return null
  const body = job?.attempt?.body
  const repeat = writable && job?.phase === 'uncertain' ? () => void store.reconcile(id, writable) :
    writable && !send.busy && !send.draft.items.some(i => !i.info) &&
      job?.phase === 'failed' && body && !body.file_ids.some(store.drafts.removed) &&
      !body.skill_ids.some(store.drafts.skillUnavailable) && !models.isError && available(models.data, body.model)
      ? () => void store.send(id, body, writable) : undefined
  const anchor = progressAnchor(messages, job)
  const feedback = job && <GenerationFeedback key={job.attempt?.key ?? job.requestId} job={job} progress={!!anchor} repeat={repeat}
    check={job.phase === 'busy' ? () => void store.checkBusy(id) : undefined}
    edit={writable && !send.busy && job.phase === 'failed' && body ? () => {
      void send.restore(body).then(() => setDraft({ text: body.text }))
    } : undefined} />
  const retry = <LoadError title="Не удалось загрузить сообщения" busy={query.isFetching}
    compact={!!messages.length} retry={() => query.isFetchNextPageError ? query.fetchNextPage() : query.refetch()} />
  if (query.isError && !messages.length) return retry

  let content = <div className={styles.center}><ChatEmptyState /></div>
  if (loadingChat || (!job?.prompt && chatId && (query.isPending || !query.isFetchedAfterMount))) {
    content = <div className={styles.center}>
      <Spin delay={175} style={{ color: token.colorPrimary }} aria-label="Загрузка переписки" />
    </div>
  } else if (messages.length || query.hasNextPage || job) {
    content = <MessageList messages={messages} user={currentUserId} catalog={models.data}
      feedback={feedback} tracking={job?.phase === 'tracking'} afterId={anchor ?? job?.messageId} submittedId={job?.prompt?.message_id}>
      {query.isError ? retry : query.hasNextPage &&
        <Button type="link" style={{ color: token.colorPrimary }} loading={query.isFetchingNextPage} disabled={query.isFetching}
          onClick={() => query.fetchNextPage()}>Загрузить предыдущие сообщения</Button>}
    </MessageList>
  }
  return <div className={styles.conversation} {...fileDropHandlers(canDrop, setDragging, send.add)}>
    {content}
    <MessageComposer canWrite={canWrite} loadingChat={loadingChat} send={send} draft={draft}
      fileControl={props.fileControl} skillControl={props.skillControl} />
    {dragging && canDrop && <div role="status" className={styles.drop}>
      <UploadOutlined />
      <strong>Перетащите файлы сюда</strong>
      <span>Файлы будут прикреплены к сообщению</span>
    </div>}
  </div>
}
