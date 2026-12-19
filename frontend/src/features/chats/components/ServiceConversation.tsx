import { SafetyCertificateOutlined } from '@ant-design/icons'
import { Button, Spin } from 'antd'
import { useLayoutEffect, useRef, type ReactNode } from 'react'
import MarkdownPreview from '../../../app/components/MarkdownPreview'
import { DataState } from '../../../shared/ui/DataState'
import type { Message } from '../api/chatsApi'
import { MessageItem } from './MessageItem'
import history from './MessageList.module.css'
import styles from './ServiceConversation.module.css'

export function ServiceConversation({ user, messages, highlightId, attachments, loadOlder, fetchingOlder, requestAction }: {
  user: string, messages: Message[], highlightId?: string, attachments?: (ids: string[]) => ReactNode,
  loadOlder?: () => void, fetchingOlder?: boolean,
  requestAction?: (requestId: string) => ReactNode,
}) {
  const highlighted = useRef<HTMLElement>(null)
  const scrolled = useRef<string>(undefined)
  const found = !!highlightId && messages.some(message => message.message_id === highlightId)
  useLayoutEffect(() => {
    if (!found || scrolled.current === highlightId || !highlighted.current) return
    highlighted.current.scrollIntoView({ block: 'center' })
    scrolled.current = highlightId
  }, [found, highlightId])

  if (!messages.length && !loadOlder && !fetchingOlder) return <DataState kind="empty" title="В чате нет сообщений" />
  return <section className={`${history.column} ${styles.history}`} aria-label="История сообщений">
    {loadOlder && <Button color="primary" variant="link" loading={fetchingOlder} onClick={loadOlder}>
      Загрузить предыдущие сообщения
    </Button>}
    {!loadOlder && fetchingOlder && <div className={styles.progress}><Spin delay={150} aria-label="Загрузка истории" /></div>}
    {messages.map(message => {
      const selected = found && message.message_id === highlightId
      return <MessageItem key={message.message_id} user={user} message={message} service={{
        body: <MarkdownPreview source={message.text} linked={false} />,
        attachments: message.file_ids.length > 0 ? attachments?.(message.file_ids) : undefined,
        after: requestAction && message.role === 'user' && message.request_id?.trim() ?
          <div className={styles.requestAction}>{requestAction(message.request_id)}</div> : undefined,
        className: selected ? styles.highlight : undefined,
        ref: selected ? highlighted : undefined,
        marker: selected ? <p className={styles.marker}><SafetyCertificateOutlined /> Сообщение связано с инцидентом</p> : undefined,
      }} />
    })}
  </section>
}
