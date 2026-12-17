import { Alert } from 'antd'
import type { Message } from '../api/chatsApi'
import { formatMessageTime } from '../lib/formatMessageTime'
import { authorName } from '../lib/messageHistory'
import { MessageSources } from './MessageSources'
import styles from './MessageItem.module.css'

export function MessageItem({ message, user }: { message: Message, user: string }) {
  const assistant = message.role === 'assistant'
  return <article className={assistant ? styles.assistant : styles.user} data-message={message.message_id}>
    <header>
      <strong>{authorName(message, user)}</strong>
      {assistant && message.model_id && <span>{message.model_id}</span>}
      <time dateTime={message.created_at} title={new Date(message.created_at).toLocaleString('ru-RU')}>
        {formatMessageTime(message.created_at)}
      </time>
    </header>
    <div className={styles.bubble}>
      <div className={styles.text}>{message.text}</div>
      <MessageSources sources={message.sources} />
      {message.warnings.map((warning, i) =>
        <Alert key={i} type="warning" showIcon title={warning.message} />)}
    </div>
  </article>
}
