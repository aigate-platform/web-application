import { LeftOutlined } from '@ant-design/icons'
import { useQuery } from '@tanstack/react-query'
import { Spin } from 'antd'
import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../../../api/errors'
import workspace from '../../../app/components/WorkspacePage.module.css'
import detail from '../../../app/components/WorkspaceDetail.module.css'
import type { components } from '../../../api/generated/schema'
import { formatUtcDateTime } from '../../../shared/lib/formatUtcDateTime'
import { DataState } from '../../../shared/ui/DataState'
import { FilePager } from '../../files/components/FilePager'
import { denied } from '../../files/model/useFileInfo'
import styles from './ServiceContextPage.module.css'

type InvestigationContext = components['schemas']['InvestigationContext']
const contextDelivery: Record<InvestigationContext['delivery'], string> = {
  not_sent: 'Не отправлен',
  attempted_unknown: 'Результат неизвестен',
  provider_responded: 'Ответ получен',
}

function ContextRecord({ record, number }: { record: InvestigationContext, number: number }) {
  const { date, time } = formatUtcDateTime(record.created_at)
  return <article className={detail.card}>
    <h2>Проверка DLP № {number}</h2>
    <dl className={detail.fields}>
      <div><dt>Дата и время (UTC)</dt><dd><time dateTime={record.created_at}>{date} {time}</time></dd></div>
      <div><dt>Модель</dt><dd>{record.model_id ?? '—'}</dd></div>
      <div><dt>ID запроса</dt><dd>{record.request_id}</dd></div>
      <div><dt>ID проверки DLP</dt><dd>{record.check_id}</dd></div>
      <div><dt>Статус отправки контекста</dt><dd>{contextDelivery[record.delivery]}</dd></div>
    </dl>
    <section className={styles.contextSection}>
      <h3>Фрагменты контекста</h3>
      {record.fragments.length > 0 ? <ol className={styles.contextFragments} aria-label="Фрагменты контекста">
        {record.fragments.map((fragment, index) => <li key={`${index}:${fragment.id}`}>
          <div className={styles.contextFragmentHeading}>
            <h4>Фрагмент {index + 1}</h4>
            <span className={styles.contextFragmentId} title={fragment.id}>{fragment.id}</span>
          </div>
          <pre className={styles.contextText}>{fragment.text}</pre>
        </li>)}
      </ol> : <p className={styles.contextEmpty}>В этой проверке нет фрагментов</p>}
    </section>
  </article>
}

interface Props {
  queryScope: readonly string[]
  back: { to: string, label: string }
  list: (cursor: string | undefined, signal: AbortSignal) => Promise<{ items: InvestigationContext[], next_cursor?: string }>
  enabled?: boolean
  unavailable?: boolean
  failure?: { error: unknown, busy: boolean, retry: () => void }
}

export function ServiceContextPage({ queryScope, back, list, enabled = true, unavailable, failure }: Props) {
  const [cursors, setCursors] = useState<{ cursor: string, offset: number }[]>([])
  const top = useRef<HTMLElement>(null)
  const currentPage = cursors.at(-1)
  const cursor = currentPage?.cursor
  const offset = currentPage?.offset ?? 0
  const context = useQuery({
    queryKey: [...queryScope, cursor],
    queryFn: ({ signal }) => list(cursor, signal),
    enabled,
    gcTime: 0,
  })
  const failed = failure ?? (context.isError ? {
    error: context.error, busy: context.isFetching, retry: () => { void context.refetch() },
  } : undefined)
  const expired = failed?.error instanceof ApiError && failed.error.status === 410
  const accessLost = expired || denied(failed?.error) || unavailable
  const page = context.data
  const next = page?.next_cursor
  const nextCursor = next && !cursors.some(page => page.cursor === next) ? next : undefined
  function changePage(update: (current: typeof cursors) => typeof cursors) {
    setCursors(update)
    top.current?.scrollIntoView({ block: 'start' })
  }
  return <section ref={top} className={`${workspace.page} ${detail.page}`} aria-label="Обработанный контекст">
    <Link className={detail.link} to={back.to}>
      <LeftOutlined /> {back.label}
    </Link>
    {failed || accessLost ? <DataState kind={accessLost ? 'denied' : 'error'}
      title={expired ? 'Срок доступа к контексту истёк' : accessLost ?
        'Контекст недоступен' : 'Не удалось загрузить обработанный контекст'}
      busy={failed?.busy} retryDenied retry={failed?.retry} /> :
      !enabled || !page ? <div className={detail.loading}>
        <Spin delay={150} aria-label="Загрузка обработанного контекста" />
      </div> : <>
        {page.items.length ? page.items.map((record, index) =>
          <ContextRecord key={`${index}:${record.check_id}`} record={record} number={offset + index + 1} />) :
          <DataState kind="empty" title="Записей обработанного контекста нет" />}
        <FilePager label="Страницы обработанного контекста" index={cursors.length} hasNext={!!nextCursor}
          busy={context.isFetching} nextLabel="Вперёд" back={() => changePage(current => current.slice(0, -1))}
          next={() => {
            if (nextCursor) changePage(current => current.some(page => page.cursor === nextCursor) ? current :
              [...current, { cursor: nextCursor, offset: offset + page.items.length }])
          }} />
      </>}
  </section>
}
