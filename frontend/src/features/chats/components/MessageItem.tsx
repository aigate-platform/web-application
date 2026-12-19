import { MessageAttachments } from '../../files/components/MessageAttachments'
import { Alert } from 'antd'
import type { ReactNode, Ref } from 'react'
import { modelName } from '../lib/generation'
import type { Catalog, Message } from '../api/chatsApi'
import { formatMessageTime } from '../lib/formatMessageTime'
import { authorName } from '../lib/messageHistory'
import { MessageSources } from './MessageSources'
import styles from './MessageItem.module.css'

export function MessageItem({ message, user, catalog, tracking, service }: {
  tracking?: boolean, message: Message, user: string, catalog?: Catalog,
  service?: { attachments?: ReactNode, body: ReactNode, marker?: ReactNode, after?: ReactNode, className?: string, ref?: Ref<HTMLElement> },
}) {
  const assistant = message.role === 'assistant'
  const alignment = assistant ? styles.assistant : styles.user
  const model = assistant && message.model_id ? modelName(catalog, message.model_id) : undefined
  return <article className={service?.className ? alignment + ' ' + service.className : alignment}
    data-message={message.message_id} ref={service?.ref}>
    {service?.marker}
    <header className={service ? styles.serviceHeader : undefined}>
      <strong>{authorName(message, service ? undefined : user)}</strong>
      {model && <span className={service ? styles.serviceModel : undefined} title={service ? model : undefined}>{model}</span>}
      <time dateTime={message.created_at} title={new Date(message.created_at).toLocaleString('ru-RU')}>
        {formatMessageTime(message.created_at)}
      </time>
    </header>
    {service ? service.attachments : !assistant && message.file_ids.length > 0 &&
        <MessageAttachments user={user} chat={message.chat_id} ids={message.file_ids} tracking={!!tracking} />}
    <div className={styles.bubble}>
      {service ? service.body : <div className={styles.text}>{message.text}</div>}
      <MessageSources sources={message.sources} linked={!service} />
      {message.warnings.map((warning, i) =>
        <Alert key={i} type="warning" showIcon title={warning.code === 'RESTORE_INCOMPLETE' ? 'Некоторые данные не удалось восстановить в исходном виде.' : warning.message} />)}
    </div>
    {service?.after}
  </article>
}
