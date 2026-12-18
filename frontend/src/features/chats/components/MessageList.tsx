import { Fragment, type ReactNode } from 'react'
import type { Catalog, Message } from '../api/chatsApi'
import { useMessageScroll } from '../model/useMessageScroll'
import { MessageItem } from './MessageItem'
import scrollStyles from './ChatScrollbar.module.css'
import styles from './MessageList.module.css'

export function MessageList({ messages, user, children, catalog, feedback, tracking, afterId, submittedId }: {
  tracking?: boolean, catalog?: Catalog, feedback?: ReactNode, afterId?: string, submittedId?: string
  messages: Message[], user: string, children: ReactNode
}) {
  const scroll = useMessageScroll(messages.at(-1)?.message_id, submittedId)
  const status = <Fragment key="generation-feedback">{feedback}</Fragment>
  const rows = messages.flatMap(message => {
    const row = <MessageItem key={'message:' + message.message_id} tracking={tracking && (!afterId || message.message_id === afterId)}
      message={message} user={user} catalog={catalog} />
    return message.message_id === afterId ? [row, status] : [row]
  })
  if (!messages.some(item => item.message_id === afterId)) rows.push(status)
  return <div {...scroll} className={styles.list + ' ' + scrollStyles.scrollbar} role="region" aria-label="История сообщений" tabIndex={0}>
    <div className={styles.column}>
      {children}
      {rows}
    </div>
  </div>
}
