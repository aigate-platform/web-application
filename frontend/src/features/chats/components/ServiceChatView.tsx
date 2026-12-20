import { InfoCircleOutlined, LeftOutlined, LockOutlined } from '@ant-design/icons'
import { Spin } from 'antd'
import type { ComponentProps, ReactNode } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../../../api/errors'
import type { components } from '../../../api/generated/schema'
import workspace from '../../../app/components/WorkspacePage.module.css'
import detail from '../../../app/components/WorkspaceDetail.module.css'
import { formatUtcDateTime } from '../../../shared/lib/formatUtcDateTime'
import { DataState } from '../../../shared/ui/DataState'
import { serviceAccessLost } from '../lib/messageHistory'
import { serviceChatProjectName } from '../lib/serviceChatProject'
import { ServiceConversation } from './ServiceConversation'
import styles from './ServiceChatView.module.css'

function UtcTime({ timestamp }: { timestamp: string }) {
  const { date, time } = formatUtcDateTime(timestamp)
  return <time dateTime={timestamp}>{date} {time} UTC</time>
}

type Props = ComponentProps<typeof ServiceConversation> & {
  chat?: components['schemas']['ServiceChat'], ownerName?: string, administrative?: boolean,
  related?: ReactNode,
  back: { to: string, label: string }, pending: boolean, unavailable?: boolean,
  failure?: { error: unknown, busy: boolean, retry: () => void },
}

export function ServiceChatView({ chat, ownerName, administrative, related, back, pending, unavailable, failure, ...conversation }: Props) {
  const expired = failure?.error instanceof ApiError && failure.error.status === 410
  const denied = unavailable || serviceAccessLost(failure?.error)
  const author = chat && conversation.messages.find(message => message.author?.user_id === chat.owner_id)?.author
  return <section className={`${workspace.page} ${detail.page}`} aria-label="Служебный просмотр чата">
    <Link className={detail.link} to={back.to}><LeftOutlined /> {back.label}</Link>
    {failure || denied ? <DataState kind={denied ? 'denied' : 'error'}
      title={expired ? 'Срок доступа к чату истёк' : denied ? 'Чат недоступен' : 'Не удалось загрузить чат'}
      retryDenied busy={failure?.busy} retry={failure?.retry} /> :
      !chat || pending ? <div className={detail.loading}>
        <Spin delay={150} aria-label="Загрузка чата" />
      </div> : <>
        <header className={styles.metadata}>
          <div className={styles.heading}>
            <h2>{chat.title}</h2>
            <span className={styles.readOnly}><LockOutlined aria-hidden="true" /> Только чтение</span>
          </div>
          <dl className={styles.fields}>
            <div><dt>Владелец</dt><dd>{ownerName || author?.display_name || chat.owner_id}</dd></div>
            <div><dt>ID чата</dt><dd>{chat.chat_id}</dd></div>
            <div><dt>Проект</dt><dd>{serviceChatProjectName(chat) ?? '—'}</dd></div>
            {administrative && <div><dt>Состояние</dt><dd>{chat.deleted_at === null ? 'Не удалён' : 'Удалён'}</dd></div>}
          </dl>
          {related && <div className={styles.related}>{related}</div>}
          {chat.deleted_at && <section className={styles.deleted}>
            <h3>Чат удалён</h3>
            <dl className={styles.fields}>
              <div><dt>Дата удаления</dt><dd><UtcTime timestamp={chat.deleted_at} /></dd></div>
              <div><dt>ID удалившего пользователя</dt><dd>{chat.deleted_by ?? '—'}</dd></div>
              <div><dt>Окончательное удаление</dt><dd>{chat.purge_after ? <UtcTime timestamp={chat.purge_after} /> : '—'}</dd></div>
            </dl>
          </section>}
          <p className={styles.auditNote}>
            <InfoCircleOutlined aria-hidden="true" />
            <span>Служебный просмотр регистрируется в журнале аудита.</span>
          </p>
        </header>
        <ServiceConversation {...conversation} />
      </>}
  </section>
}
