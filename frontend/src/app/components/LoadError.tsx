import { DisconnectOutlined, LockOutlined, ReloadOutlined } from '@ant-design/icons'
import { Button } from 'antd'
import styles from './LoadError.module.css'

export function LoadError({ title, description, denied, retry, busy, compact, back }: {
  title: string, description?: string, denied?: boolean, retry?: () => void,
  busy?: boolean, compact?: boolean, back?: () => void
}) {
  const Icon = denied ? LockOutlined : DisconnectOutlined
  return <div role="alert" className={styles.state} data-compact={compact}>
    <span className={styles.icon}><Icon /></span>
    <div className={styles.title}>{title}</div>
    <div>{description ?? (denied ? 'Объект удалён или у вас нет доступа.' : 'Проверьте соединение и попробуйте ещё раз.')}</div>
    <div className={styles.actions}>
      {!denied && retry && <Button type="text" loading={busy} icon={<ReloadOutlined />} onClick={retry}>Повторить</Button>}
      {back && <Button type="text" onClick={back}>К моим чатам</Button>}
    </div>
  </div>
}
