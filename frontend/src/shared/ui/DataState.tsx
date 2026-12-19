import { DisconnectOutlined, InboxOutlined, LockOutlined, ReloadOutlined } from '@ant-design/icons'
import { Button } from 'antd'
import type { ReactNode } from 'react'
import styles from './DataState.module.css'

const states = {
  denied: { icon: LockOutlined, title: 'Раздел недоступен', description: 'Нет доступа к запрошенным данным.' },
  error: { icon: DisconnectOutlined, title: 'Не удалось получить данные', description: 'Проверьте соединение и попробуйте ещё раз.' },
  empty: { icon: InboxOutlined, title: 'Нет данных', description: undefined },
}

export function DataState({ kind, title, description, retry, retryDenied, busy, inline, compact, children }: {
  kind: keyof typeof states, title?: string, description?: string, retry?: () => void,
  retryDenied?: boolean, busy?: boolean, inline?: boolean, compact?: boolean, children?: ReactNode,
}) {
  const { icon: Icon, title: defaultTitle, description: defaultDescription } = states[kind]
  const message = description ?? defaultDescription
  const content = <div role={kind === 'empty' ? 'status' : 'alert'} className={styles.state} data-compact={compact}>
    <span className={styles.icon} aria-hidden="true"><Icon /></span>
    <div className={styles.title}>{title ?? defaultTitle}</div>
    {message && <div>{message}</div>}
    <div className={styles.actions}>
      {(kind === 'error' || (kind === 'denied' && retryDenied)) && retry && <Button type="text" loading={busy} icon={<ReloadOutlined />}
        onClick={retry}>Повторить</Button>}
      {children}
    </div>
  </div>
  return inline ? content : <div className={styles.section}>{content}</div>
}
