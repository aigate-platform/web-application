import { useQuery } from '@tanstack/react-query'
import { ConfigProvider, DatePicker, Select, Spin, Table, Typography, type TableColumnsType } from 'antd'
import { useState, type ComponentProps } from 'react'
import { Link, Outlet, useNavigate } from 'react-router'
import workspace from '../../../app/components/WorkspacePage.module.css'
import { incidentsPath } from '../../../app/router/navigation'
import { DataState } from '../../../shared/ui/DataState'
import { FilePager } from '../../files/components/FilePager'
import { denied } from '../../files/model/useFileInfo'
import { listIncidents, type Incident, type IncidentFilters } from '../api/incidentsApi'
import { formatIncidentDate, incidentPeriod } from '../model/incidentDates'
import { delivery, kinds } from '../model/incidentLabels'
import styles from './IncidentsPage.module.css'

function incidentUrl(id: string) {
  return incidentsPath + '/' + encodeURIComponent(id)
}

const columns: TableColumnsType<Incident> = [
  { title: <span className={styles.dateHeading}>Дата и время (UTC)</span>, width: '13%', render: (_, item) => {
    const { date, time } = formatIncidentDate(item.created_at)
    return <Link className={styles.dateLink} to={incidentUrl(item.incident_id)}
      aria-label={`Открыть инцидент ${item.incident_id}`} onClick={event => event.stopPropagation()}>
      <time dateTime={item.created_at} className={styles.date}>
        <span>{date}</span>
        <Typography.Text type="secondary">{time}</Typography.Text>
      </time>
    </Link>
  } },
  { title: 'Пользователь', dataIndex: 'user_id', width: 'max(180px, calc(30.5cqw - 76px))', ellipsis: true },
  { title: 'Модель', dataIndex: 'model_id', ellipsis: true, render: value => value ?? '—' },
  { title: 'Тип события', width: 152, className: styles.eventType, render: (_, item) =>
    <Typography.Text type={item.kind === 'technical_error' ? 'danger' : undefined}>
      {kinds[item.kind]}
    </Typography.Text> },
  { title: 'Замены', dataIndex: 'replacement_count', width: '10%', align: 'center' },
  { title: 'Вызов модели', width: '19%', render: (_, item) => delivery[item.delivery] },
]

export function IncidentsPage({ user, viewing = false }: { user: string, viewing?: boolean }) {
  const navigate = useNavigate()
  const [period, setPeriod] = useState<ComponentProps<typeof DatePicker.RangePicker>['value']>(null)
  const [periodOpen, setPeriodOpen] = useState(false)
  const [filters, setFilters] = useState<IncidentFilters>({})
  const [cursors, setCursors] = useState<string[]>([])
  const query = useQuery({
    queryKey: ['incidents', user, filters, cursors.at(-1)],
    queryFn: ({ signal }) => listIncidents(filters, cursors.at(-1), signal),
    enabled: !viewing,
    gcTime: 0,
  })

  function applyFilters(change: IncidentFilters) {
    setFilters(current => ({ ...current, ...change }))
    setCursors([])
  }

  if (viewing) return <Outlet />

  if (query.isError) {
    const unavailable = denied(query.error)
    return <section className={workspace.page} aria-label="Инциденты ИБ">
      <DataState kind={unavailable ? 'denied' : 'error'}
        title={unavailable ? undefined : 'Не удалось получить инциденты'}
        retry={() => { void query.refetch() }} busy={query.isFetching} retryDenied />
    </section>
  }
  if (query.isPending && query.errorUpdatedAt) {
    return <section className={workspace.page} aria-label="Инциденты ИБ">
      <div className={styles.loading}><Spin delay={150} /></div>
    </section>
  }

  const next = query.data?.next_cursor
  const nextCursor = query.isSuccess && next && !cursors.includes(next) ? next : undefined
  const compactPeriod = !periodOpen && !period?.some(Boolean)
  return <section className={workspace.page} aria-label="Инциденты ИБ">
    <div className={workspace.controls}>
      <DatePicker.RangePicker className={compactPeriod ? `${styles.period} ${styles.periodCompact}` : styles.period}
        format="DD.MM.YYYY" placeholder={[compactPeriod ? 'Период (UTC)' : 'Дата начала', 'Дата окончания']}
        open={periodOpen} onOpenChange={setPeriodOpen}
        allowEmpty={[true, true]} value={period} onChange={dates => {
          setPeriod(dates)
          applyFilters(incidentPeriod(dates?.[0]?.format('YYYY-MM-DD') ?? null, dates?.[1]?.format('YYYY-MM-DD') ?? null))
        }} />
      <Select<Incident['kind']> className={styles.kindFilter} aria-label="Тип события"
        placeholder="Все типы событий" allowClear value={filters.kind}
        options={[
          { value: 'masking', label: kinds.masking },
          { value: 'technical_error', label: kinds.technical_error },
        ]} onChange={kind => applyFilters({ kind })} />
    </div>
    <div className={`${workspace.table} ${styles.table}`} hidden={query.isPending}>
      <ConfigProvider theme={{ components: { Table: { rowHoverBg: '#f2eff4' } } }}>
        <Table<Incident> size="small" rowKey="incident_id" columns={columns} dataSource={query.data?.items}
          pagination={false} tableLayout="fixed" scroll={{ x: 840 }}
          locale={{ emptyText: query.isPending ? null : <DataState inline kind="empty" title="Инциденты не найдены" /> }}
          onRow={item => ({ onClick: () => { void navigate(incidentUrl(item.incident_id)) } })} />
      </ConfigProvider>
    </div>
    {query.isPending && <div className={styles.loading}><Spin delay={150} /></div>}
    <FilePager label="Страницы журнала инцидентов" index={cursors.length} hasNext={!!nextCursor}
      busy={query.isFetching} nextLabel="Вперёд" back={() => setCursors(current => current.slice(0, -1))}
      next={() => { if (nextCursor) setCursors(current => current.includes(nextCursor) ? current : [...current, nextCursor]) }} />
  </section>
}
