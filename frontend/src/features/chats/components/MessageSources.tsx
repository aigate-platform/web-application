import { FileTextOutlined, MessageOutlined } from '@ant-design/icons'
import type { Message } from '../api/chatsApi'
import { sourceHref } from '../lib/messageHistory'
import styles from './MessageItem.module.css'

export function MessageSources({ sources, linked = true }: Pick<Message, 'sources'> & { linked?: boolean }) {
  if (!sources.length) return null
  return <div className={styles.sources}>
    <strong>Источники</strong>
    {sources.map((source, i) => {
      const href = linked && sourceHref(source.href)
      return <div key={i}>
        {source.kind === 'file' ? <FileTextOutlined /> : <MessageOutlined />}{' '}
        {href ? <a href={href}>{source.label}</a> : source.label}
      </div>
    })}
  </div>
}
