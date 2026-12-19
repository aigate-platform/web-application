import { FileTextOutlined, LeftOutlined, MessageOutlined, PaperClipOutlined, RightOutlined, UserOutlined } from '@ant-design/icons'
import { useQuery } from '@tanstack/react-query'
import { Avatar, Spin, Typography } from 'antd'
import type { ReactNode } from 'react'
import { Link } from 'react-router'
import workspace from '../../../app/components/WorkspacePage.module.css'
import { incidentsPath } from '../../../app/router/navigation'
import { DataState } from '../../../shared/ui/DataState'
import messageStyles from '../../chats/components/MessageItem.module.css'
import { authorName } from '../../chats/lib/messageHistory'
import { denied } from '../../files/model/useFileInfo'
import { getIncident, type IncidentDetail } from '../api/incidentsApi'
import { formatIncidentDate } from '../model/incidentDates'
import { delivery, kinds } from '../model/incidentLabels'
import styles from './IncidentsPage.module.css'

function UtcTime({ timestamp, showZone = false }: { timestamp: string, showZone?: boolean }) {
  const { date, time } = formatIncidentDate(timestamp)
  return <time dateTime={timestamp}>{date} {time}{showZone && ' UTC'}</time>
}

function IncidentInfo({ incident, original_message }: IncidentDetail) {
  const author = original_message?.author
  const displayName = author?.user_id === incident.user_id ? author.display_name.trim() : undefined
  const fields: [string, ReactNode][] = [
    ['Тип события', kinds[incident.kind]],
    ['Дата и время (UTC)', <UtcTime timestamp={incident.created_at} />],
    ['Пользователь', displayName || incident.user_id],
    ['Модель', incident.model_id ?? '—'],
    ['Количество замен', incident.replacement_count],
    ['Вызов модели', delivery[incident.delivery]],
    ['Правила DLP', incident.rule_ids.length ? incident.rule_ids.join(', ') : '—'],
    ['Код ошибки', incident.error_code ?? '—'],
  ]
  return <section className={styles.detailCard}>
    <h2>Общая информация</h2>
    <dl className={styles.detailFields}>
      {fields.map(([name, value]) => <div key={name}><dt>{name}</dt><dd>{value}</dd></div>)}
    </dl>
    <dl className={`${styles.detailFields} ${styles.detailIds}`}>
      <div><dt>ID инцидента</dt><dd>{incident.incident_id}</dd></div>
      <div><dt>ID запроса</dt><dd>{incident.request_id}</dd></div>
    </dl>
  </section>
}

const materials = [
  { segment: 'chat', label: 'Связанный чат', description: 'Полная история переписки', icon: MessageOutlined, flag: 'chat_available' },
  { segment: 'context', label: 'Обработанный контекст', description: 'Контекст, подготовленный для модели', icon: FileTextOutlined, flag: 'context_available' },
  { segment: 'files', label: 'Файлы', description: 'Связанные с инцидентом материалы', icon: PaperClipOutlined, flag: 'chat_available' },
] as const

function InvestigationMaterials({ incident, path }: { incident: IncidentDetail, path: string }) {
  return <section className={styles.detailCard}>
    <h2>Материалы расследования</h2>
    <ul className={styles.materials}>
      {materials.map(({ segment, label, description, icon: Icon, flag }) => {
        const available = incident[flag]
        const content = <>
          <Icon className={styles.materialIcon} aria-hidden="true" />
          <span>
            <strong>{label}</strong>
            <small>{description}</small>
          </span>
          {available ? <RightOutlined className={styles.materialArrow} aria-hidden="true" /> :
            <span className={styles.materialStatus}>Недоступно</span>}
        </>
        return <li key={segment}>{available ?
          <Link to={path + '/' + segment} className={styles.materialRow}>{content}</Link> :
          <div className={`${styles.materialRow} ${styles.materialUnavailable}`}>{content}</div>}
        </li>
      })}
    </ul>
  </section>
}

export function IncidentDetailPage({ user, id }: { user: string, id: string }) {
  const query = useQuery({
    queryKey: ['incident', user, id],
    queryFn: ({ signal }) => getIncident(id, signal),
    gcTime: 0,
  })
  const path = incidentsPath + '/' + encodeURIComponent(id)
  const unavailable = denied(query.error)
  return <section className={`${workspace.page} ${styles.detailPage}`} aria-label="Просмотр инцидента">
    <Link to={incidentsPath} className={styles.detailLink}>
      <LeftOutlined /> К журналу
    </Link>
    {query.isError ? <DataState kind={unavailable ? 'denied' : 'error'}
      title={unavailable ? undefined : 'Не удалось получить инцидент'}
      busy={query.isFetching} retryDenied retry={() => { void query.refetch() }} /> :
      query.isPending ? <div className={styles.loading}><Spin delay={150} /></div> : <>
        <IncidentInfo {...query.data} />
        <section className={styles.detailCard}>
          <h2>Исходное сообщение</h2>
          {query.data.original_message ? <article>
            <header className={styles.messageHeader}>
              <Avatar className={styles.messageAvatar} size={36} icon={<UserOutlined />} aria-hidden="true" />
              <div>
                <strong>{authorName(query.data.original_message, user)}</strong>
                <UtcTime timestamp={query.data.original_message.created_at} showZone />
              </div>
            </header>
            <div className={`${messageStyles.text} ${styles.messageBody}`}>{query.data.original_message.text}</div>
          </article> : <Typography.Text type="secondary">Сообщение недоступно</Typography.Text>}
        </section>
        <InvestigationMaterials incident={query.data} path={path} />
      </>}
  </section>
}
