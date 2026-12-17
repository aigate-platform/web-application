import type { ReactNode } from 'react'
import type { Message } from '../api/chatsApi'
import { useMessageScroll } from '../model/useMessageScroll'
import { MessageItem } from './MessageItem'
import scrollStyles from './ChatScrollbar.module.css'
import styles from './MessageList.module.css'

export function MessageList({ messages, user, children }: {
  messages: Message[], user: string, children: ReactNode
}) {
  const scroll = useMessageScroll()
  return <div {...scroll} className={styles.list + ' ' + scrollStyles.scrollbar} role="region" aria-label="История сообщений" tabIndex={0}>
    <div className={styles.column}>
      {children}
      {messages.map(message => <MessageItem key={message.message_id} message={message} user={user} />)}
    </div>
  </div>
}
