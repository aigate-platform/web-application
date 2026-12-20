import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { Button, ConfigProvider, Select, Spin, Table } from 'antd'
import { useReducer, useState } from 'react'
import { Link, Outlet } from 'react-router'
import workspace from '../../../app/components/WorkspacePage.module.css'
import { adminChatsPath } from '../../../app/router/navigation'
import { cursorFilters } from '../../../shared/lib/cursorFilters'
import { DataState } from '../../../shared/ui/DataState'
import { SearchableFilter } from '../../../shared/ui/SearchableFilter'
import { serviceChatProjectName } from '../../chats/lib/serviceChatProject'
import fileStyles from '../../files/components/Attachments.module.css'
import { FilePager } from '../../files/components/FilePager'
import { LibrarySearch } from '../../files/components/LibraryFilters'
import { denied } from '../../files/model/useFileInfo'
import { listAdminChatFilterOptions, listAdminChats, listChatOwners, type AdminChat, type AdminChatFilters } from '../api/adminChatsApi'
import { useAdminChatOwner } from '../model/useAdminChatOwner'
import styles from './AdminChatJournal.module.css'

type OwnerOption = { value: string, label: string }

function OwnerName({ user, id }: { user: string, id: string }) {
  const name = useAdminChatOwner(user, id) || id
  return <span className={styles.truncated} title={name}>{name}</span>
}

function OwnerFilter({ user, value, onChange }: { user: string, value?: OwnerOption, onChange: (value?: OwnerOption) => void }) {
  const [search, setSearch] = useState('')
  const query = useInfiniteQuery({
    queryKey: ['adminChatOwners', user, search.trim()],
    queryFn: ({ pageParam, signal }) => listChatOwners(search, pageParam, signal),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: (last, _pages, _cursor, visited) =>
      last.next_cursor && !visited.includes(last.next_cursor) ? last.next_cursor : undefined,
    gcTime: 0,
  })
  const options = new Map<string, OwnerOption>()
  for (const page of query.data?.pages ?? []) {
    for (const account of page.items) {
      options.set(account.user_id, { value: account.user_id, label: account.display_name.trim() || account.user_id })
    }
  }
  return <Select<OwnerOption> className={styles.filter} aria-label="Владелец" placeholder="Все владельцы"
    labelInValue allowClear value={value} onChange={option => { onChange(option); setSearch('') }}
    loading={query.isFetching} options={[...options.values()]}
    showSearch={{ filterOption: false, onSearch: setSearch, searchValue: search }}
    notFoundContent={query.isError ? 'Не удалось загрузить пользователей' : query.isPending ? <Spin size="small" /> : 'Нет совпадений'}
    popupRender={menu => <>{menu}{(query.isError || query.hasNextPage) &&
      <Button type="text" block loading={query.isFetching} onMouseDown={event => event.preventDefault()} onClick={() => {
        if (query.isError && !query.isFetchNextPageError) void query.refetch()
        else void query.fetchNextPage({ cancelRefetch: false })
      }}>{query.isError ? 'Повторить' : 'Ещё пользователи'}</Button>}
    </>} />
}

const states = [
  { value: 'active', label: 'Не удалён' },
  { value: 'deleted', label: 'Удалён' },
]

export function AdminChatJournal({ user, viewing = false }: { user: string, viewing?: boolean }) {
  const [{ filters, cursors }, dispatch] = useReducer(cursorFilters<AdminChatFilters>, { filters: {}, cursors: [] })
  const [owner, setOwner] = useState<OwnerOption>()
  const cursor = cursors.at(-1)
  const query = useQuery({
    queryKey: ['adminChats', user, filters, cursor],
    queryFn: ({ signal }) => listAdminChats(filters, cursor, signal),
    enabled: !viewing,
    gcTime: 0,
  })
  const projectOptions = useQuery({
    queryKey: ['adminChatFilterOptions', user],
    queryFn: ({ signal }) => listAdminChatFilterOptions(signal),
    enabled: !viewing,
  })

  function applyFilters(change: AdminChatFilters) {
    dispatch({ type: 'filter', change })
  }

  function resetFilters() {
    dispatch({ type: 'reset' })
    setOwner(undefined)
  }

  if (viewing) return <Outlet />
  if (query.isError) {
    const unavailable = denied(query.error)
    return <section className={workspace.page} aria-label="Журнал чатов">
      <DataState kind={unavailable ? 'denied' : 'error'}
        title={unavailable ? undefined : 'Не удалось загрузить журнал чатов'}
        retryDenied retry={() => { void query.refetch() }} busy={query.isFetching} />
    </section>
  }
  const loading = <div className={fileStyles.failure}><Spin delay={150} aria-label="Загрузка журнала чатов" /></div>
  if (query.isPending && query.errorUpdatedAt) return <section className={workspace.page} aria-label="Журнал чатов">
    {loading}
  </section>
  const next = query.data?.next_cursor
  const nextCursor = next && !cursors.includes(next) ? next : undefined
  const hasFilters = !!(filters.q?.trim() || filters.user_id || filters.project_id?.trim() || filters.deleted !== undefined)
  return <section className={workspace.page} aria-label="Журнал чатов">
    <div className={`${workspace.controls} ${styles.toolbar}`}>
      <div className={styles.search}>
        <LibrarySearch label="Поиск чатов" value={filters.q ?? ''} change={q => applyFilters({ q })} />
      </div>
      <OwnerFilter user={user} value={owner} onChange={option => {
        setOwner(option)
        applyFilters({ user_id: option?.value })
      }} />
      <SearchableFilter className={styles.filter} aria-label="Проект" placeholder="Все проекты"
        value={filters.project_id} disabled={!projectOptions.isSuccess} loading={projectOptions.isFetching}
        options={projectOptions.data?.projects.map(project => ({
          value: project.project_id, label: serviceChatProjectName(project) ?? project.project_id,
        }))}
        onChange={project_id => applyFilters({ project_id })} />
      <Select className={styles.filter} placeholder="Все состояния" aria-label="Состояние" allowClear options={states}
        value={filters.deleted === undefined ? undefined : filters.deleted ? 'deleted' : 'active'}
        onChange={state => applyFilters({ deleted: state === undefined ? undefined : state === 'deleted' })} />
      <Button className={styles.reset} disabled={!hasFilters} onClick={resetFilters}>Сбросить</Button>
    </div>
    {projectOptions.isError && <DataState kind={denied(projectOptions.error) ? 'denied' : 'error'}
      title="Не удалось загрузить список проектов" compact retryDenied busy={projectOptions.isFetching}
      retry={() => { void projectOptions.refetch() }} />}
    {query.isPending ? loading : <>
      <div className={workspace.table}>
        <ConfigProvider theme={{ components: { Table: { rowHoverBg: '#f2eff4' } } }}>
          <Table<AdminChat> size="small" rowKey="chat_id" dataSource={query.data.items} tableLayout="fixed"
            pagination={false} scroll={{ x: 620 }}
            locale={{ emptyText: <DataState inline kind="empty" title="Чаты не найдены" /> }}
            columns={[
              { title: 'Название чата', render: (_, chat) => <Link className={`${styles.truncated} ${styles.title}`}
                title={chat.title} to={adminChatsPath + '/' + encodeURIComponent(chat.chat_id)}>{chat.title}</Link> },
              { title: 'Владелец', width: '26%', render: (_, chat) => <OwnerName user={user} id={chat.owner_id} /> },
              { title: 'Проект', dataIndex: 'project_id', width: '22%', ellipsis: true,
                render: (_, chat) => serviceChatProjectName(chat) ?? <span className={styles.muted}>—</span> },
              { title: 'Состояние', width: 124, render: (_, chat) => chat.deleted_at === null ? 'Не удалён' :
                <span className={styles.deleted}>Удалён</span> },
            ]} />
        </ConfigProvider>
      </div>
      <FilePager label="Страницы журнала чатов" index={cursors.length} hasNext={!!nextCursor}
        busy={query.isFetching} nextLabel="Вперёд" back={() => dispatch({ type: 'back' })}
        next={() => { if (nextCursor) dispatch({ type: 'next', cursor: nextCursor }) }} />
    </>}
  </section>
}
