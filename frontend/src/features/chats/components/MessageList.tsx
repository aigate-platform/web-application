import { Fragment, type ReactNode } from 'react'
import type { Catalog, Message } from '../api/chatsApi'
import { useMessageScroll } from '../model/useMessageScroll'
import { MessageItem } from './MessageItem'
import scrollStyles from './ChatScrollbar.module.css'
import styles from './MessageList.module.css'

export function MessageList({ messages, user, children, catalog, feedback, afterId, submittedId }: {
  catalog?: Catalog, feedback?: ReactNode, afterId?: string, submittedId?: string
  messages: Message[], user: string, children: ReactNode
}) {
  const scroll = useMessageScroll(messages.at(-1)?.message_id, submittedId)
  return <div {...scroll} className={styles.list + ' ' + scrollStyles.scrollbar} role="region" aria-label="История сообщений" tabIndex={0}>
    <div className={styles.column}>
      {children}
      {messages.map(message => <Fragment key={message.message_id}>
        <MessageItem message={message} user={user} catalog={catalog} />
        {message.message_id === afterId && feedback}
      </Fragment>)}
      {!messages.some(item => item.message_id === afterId) && feedback}
    </div>
  </div>
}
