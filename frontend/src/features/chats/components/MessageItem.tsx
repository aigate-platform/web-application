import { MessageAttachments } from '../../files/components/MessageAttachments'
import { Alert } from 'antd'
import { modelName } from '../lib/generation'
import type { Catalog, Message } from '../api/chatsApi'
import { formatMessageTime } from '../lib/formatMessageTime'
import { authorName } from '../lib/messageHistory'
import { MessageSources } from './MessageSources'
import styles from './MessageItem.module.css'

export function MessageItem({ message, user, catalog, tracking }: { tracking?: boolean, message: Message, user: string, catalog?: Catalog }) {
  const assistant = message.role === 'assistant'
  return <article className={assistant ? styles.assistant : styles.user} data-message={message.message_id}>
    <header>
      <strong>{authorName(message, user)}</strong>
      {assistant && message.model_id && <span>{modelName(catalog, message.model_id)}</span>}
      <time dateTime={message.created_at} title={new Date(message.created_at).toLocaleString('ru-RU')}>
        {formatMessageTime(message.created_at)}
      </time>
    </header>
    {!assistant && message.file_ids.length > 0 &&
        <MessageAttachments user={user} chat={message.chat_id} ids={message.file_ids} tracking={!!tracking} />}
    <div className={styles.bubble}>
      <div className={styles.text}>{message.text}</div>
      <MessageSources sources={message.sources} />
      {message.warnings.map((warning, i) =>
        <Alert key={i} type="warning" showIcon title={warning.code === 'RESTORE_INCOMPLETE' ? 'Некоторые данные не удалось восстановить в исходном виде.' : warning.message} />)}
    </div>
  </article>
}
