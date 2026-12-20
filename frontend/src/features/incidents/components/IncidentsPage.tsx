import { useQuery } from '@tanstack/react-query'
import { Button, ConfigProvider, DatePicker, Select, Spin, Table, Typography, type TableColumnsType } from 'antd'
import ruDatePicker from 'antd/es/date-picker/locale/ru_RU.js'
import 'dayjs/locale/ru.js'
import { useId, useReducer, useState, type ComponentProps } from 'react'
import { Link, Outlet, useNavigate } from 'react-router'
import workspace from '../../../app/components/WorkspacePage.module.css'
import { incidentsPath } from '../../../app/router/navigation'
import { DataState } from '../../../shared/ui/DataState'
import { SearchableFilter } from '../../../shared/ui/SearchableFilter'
import { FilePager } from '../../files/components/FilePager'
import { denied } from '../../files/model/useFileInfo'
import { getIncidentFilterOptions, listIncidents, type Incident, type IncidentFilters } from '../api/incidentsApi'
import { formatIncidentDate, incidentPeriod } from '../model/incidentDates'
import { incidentJournal, initialIncidentJournal } from '../model/incidentJournal'
import { delivery, incidentModelName, incidentUserName, kinds } from '../model/incidentLabels'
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
  { title: 'Пользователь', dataIndex: 'user_id', width: 'max(180px, calc(30.5cqw - 76px))', ellipsis: true,
    render: (_, item) => incidentUserName(item) },
  { title: 'Модель', dataIndex: 'model_id', ellipsis: true, render: (_, item) => incidentModelName(item) },
  { title: 'Тип события', width: 152, className: styles.eventType, render: (_, item) =>
    <Typography.Text type={item.kind === 'technical_error' ? 'danger' : undefined}>
      {kinds[item.kind]}
    </Typography.Text> },
  { title: 'Замены', dataIndex: 'replacement_count', width: '10%', align: 'center' },
  { title: 'Вызов модели', width: '19%', render: (_, item) => delivery[item.delivery] },
]

export function IncidentsPage({ user, viewing = false }: { user: string, viewing?: boolean }) {
  const navigate = useNavigate()
  const periodId = useId()
  const [period, setPeriod] = useState<ComponentProps<typeof DatePicker.RangePicker>['value']>(null)
  const [periodOpen, setPeriodOpen] = useState(false)
  const [{ filters, cursors }, dispatch] = useReducer(incidentJournal, initialIncidentJournal)
  const query = useQuery({
    queryKey: ['incidents', user, filters, cursors.at(-1)],
    queryFn: ({ signal }) => listIncidents(filters, cursors.at(-1), signal),
    enabled: !viewing,
    gcTime: 0,
  })
  const filterOptions = useQuery({
    queryKey: ['incidentFilterOptions', user],
    queryFn: ({ signal }) => getIncidentFilterOptions(signal),
    enabled: !viewing,
  })

  function applyFilters(change: IncidentFilters) {
    dispatch({ type: 'filter', change })
  }

  function resetFilters() {
    setPeriod(null)
    setPeriodOpen(false)
    dispatch({ type: 'reset' })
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
  const options = filterOptions.data
  const dictionaryFilters = [
    { key: 'user_id', label: 'Пользователь', options: options?.users.map(item => ({ value: item.user_id, label: item.display_name?.trim() || item.user_id })) },
    { key: 'model_id', label: 'Модель', options: options?.models.map(item => ({ value: item.model_id, label: item.display_name?.trim() || item.model_id })) },
    { key: 'rule_id', label: 'Правило DLP', options: options?.rules.map(item => ({ value: item.rule_id, label: item.rule_id })) },
  ] as const
  return <section className={workspace.page} aria-label="Инциденты ИБ">
    <div className={workspace.controls}>
      <label className={styles.periodLabel} htmlFor={periodId + '-start'}>Начало периода (UTC)</label>
      <label className={styles.periodLabel} htmlFor={periodId + '-end'}>Конец периода (UTC)</label>
      <DatePicker.RangePicker className={styles.period} locale={ruDatePicker}
        id={{ start: periodId + '-start', end: periodId + '-end' }}
        format="DD.MM.YYYY" placeholder={['Период (UTC)', ' ']} separator={<span aria-hidden="true">–</span>}
        allowClear={{ label: 'Очистить период', tabIndex: 0 }}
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
      {dictionaryFilters.map(({ key, label, options }) => <SearchableFilter key={key} className={styles.kindFilter}
        aria-label={label} placeholder={label}
        value={filters[key]} options={options} disabled={!filterOptions.isSuccess} loading={filterOptions.isFetching}
        onChange={value => applyFilters({ [key]: value })} />)}
      <Button disabled={!Object.values(filters).some(Boolean)} onClick={resetFilters}>Сбросить</Button>
    </div>
    {filterOptions.isError && <DataState kind={denied(filterOptions.error) ? 'denied' : 'error'}
      title="Не удалось загрузить варианты фильтров" compact retryDenied
      retry={() => { void filterOptions.refetch() }} busy={filterOptions.isFetching} />}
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
      busy={query.isFetching} nextLabel="Вперёд" back={() => dispatch({ type: 'back' })}
      next={() => { if (nextCursor) dispatch({ type: 'next', cursor: nextCursor }) }} />
  </section>
}
