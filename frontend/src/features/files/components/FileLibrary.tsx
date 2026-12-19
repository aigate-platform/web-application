import { DataState } from '../../../shared/ui/DataState'
import { denied } from '../model/useFileInfo'
import { useState, type ComponentType, type ReactNode } from 'react'
import { Button, Grid, Modal, Spin, Table, Tabs } from 'antd'
import { DeleteOutlined } from '@ant-design/icons'
import { useChatList } from '../../chats/model/useChatList'
import { useInfiniteQuery, useMutation } from '@tanstack/react-query'
import { LibraryFilters, type Filters } from './LibraryFilters'
import { FilePager } from './FilePager'
import { nextBatch, fetchBatch, projectRows, matchesName } from '../model/library'
import { nextFileCursor } from '../model/filePages'
import { useFilePages } from '../model/useFilePages'
import { useChatGeneration } from '../../chats/model/ChatGenerationProvider'
import { filesApi, type FileInfo, type Project } from '../api/filesApi'
import { canDelete, useFiles } from '../model/useFiles'
import { formatSize } from '../lib/files'
import { ApiError } from '../../../api/errors'
import { fileIcon, FileName } from './AttachmentCard'
import { FileActions } from './MessageAttachments'
import styles from './Attachments.module.css'

function Failure({ error, retry, busy }: { error: unknown, retry: () => void, busy: boolean }) {
  return <DataState kind={denied(error) ? 'denied' : 'error'} retry={retry} busy={busy} retryDenied />
}

function FileListFailure({ query }: { query: Pick<ReturnType<typeof useFiles>['query'],
  'error' | 'isFetching' | 'isFetchNextPageError'> & {
    refetch: () => unknown, fetchNextPage: (options: { cancelRefetch: boolean }) => unknown,
  } }) {
  return <Failure error={query.error} busy={query.isFetching}
    retry={() => query.isFetchNextPageError ? query.fetchNextPage({ cancelRefetch: false }) : query.refetch()} />
}

function LibraryTable({ user, filters, rows, query, titles, projects, moreProjects, directoryBusy, incomplete }: {
  user: string, filters: Filters, rows: Map<string, FileInfo>, titles?: Map<string, string>,
  projects?: Map<string, Project>, moreProjects?: () => void, directoryBusy?: boolean, incomplete?: boolean,
  query: Pick<ReturnType<typeof useFiles>['query'], 'isPending' | 'isError' | 'hasNextPage' | 'isFetching'> & {
    refetch: () => unknown, fetchNextPage: (options: { cancelRefetch: boolean }) => unknown,
  }
}) {
  const { drafts } = useChatGeneration()
  const [target, setTarget] = useState<FileInfo>()
  const search = filters.search.trim()
  const more = query.hasNextPage || !!moreProjects
  const files = [...rows.values()].filter(file => !drafts.removed(file.file_id) && matchesName(file.filename, search))
  const load = () => query.hasNextPage ? query.fetchNextPage({ cancelRefetch: false }) : moreProjects?.()
  const page = useFilePages(files, { search, more, busy: query.isFetching || !!directoryBusy, failed: query.isError, load })
  const projectOf = (file: FileInfo) => projects?.get(file.scope.project_id ?? '')
  const wide = Grid.useBreakpoint().md
  const deletion = useMutation({
    mutationFn: filesApi.remove, retry: false,
    onSuccess: (_, id) => {
      drafts.forget(id)
      setTarget(undefined)
    },
    onError: (error, id) => {
      if (error instanceof ApiError && [403, 404].includes(error.status ?? 0)) {
        if (error.status === 404) drafts.forget(id)
        setTarget(undefined)
        void query.refetch()
      }
    },
  })
  if (query.isPending) return <div className={styles.failure}><Spin delay={150} /></div>
  const scope = (file: FileInfo) => projectOf(file)?.title ??
    (file.scope.chat_id ? titles?.get(file.scope.chat_id) ?? file.scope.chat_id : 'Личные файлы')
  const empty = search && more ? 'На просмотренных страницах совпадений нет' :
    incomplete ? 'В доступных проектах совпадений нет' :
    search || filters.id ? 'Файлы не найдены' : projects ? 'В проектах пока нет файлов' : 'В личной библиотеке пока нет файлов'
  return <>
    {deletion.isError && !target && <DataState inline kind="denied" title="Файл недоступен"
      description="Файл удалён или у вас нет права его удалить." />}
    <div className={styles.table}>
      <Table<FileInfo> tableLayout="fixed" rowKey="file_id" dataSource={page.items} pagination={false}
        size="small" locale={{ emptyText: <DataState inline kind="empty" title={empty} /> }}
        columns={[
          { title: 'Название файла', render: (_, file) => {
            const Icon = fileIcon(file.filename)
            return <>
              <div className={styles.name}><Icon className={styles.icon} /><FileName name={file.filename} /></div>
              {!wide && <small className={styles.meta} title={scope(file)}>{formatSize(file.size_bytes)} · {scope(file)}</small>}
            </>
          } },
          { title: 'Размер', hidden: !wide, width: '15%', render: (_, file) => formatSize(file.size_bytes) },
          { title: projects ? 'Проект' : 'Чат', hidden: !wide, width: '24%', ellipsis: true, render: (_, file) => scope(file) },
          { title: 'Действия', align: 'center', width: 'var(--file-actions-width)', render: (_, file) =>
            <div className={styles.actions}>
              <FileActions user={user} info={file} />
              {canDelete(file, projectOf(file)) && <Button title="Удалить файл" type="text" size="small" icon={<DeleteOutlined />}
                aria-label={'Удалить ' + file.filename} onClick={() => { deletion.reset(); setTarget(file) }} />}
            </div> },
        ]} />
    </div>
    {search && more && <div className={styles.progress} role="status">
      {page.busy ? 'Проверяем файлы…' : 'Поиск по загруженным страницам. Остались непроверенные файлы.'}
    </div>}
    <FilePager {...page} />
    {target && rows.has(target.file_id) && <Modal open title="Удалить файл из библиотеки?" okText="Удалить" cancelText="Отмена"
      confirmLoading={deletion.isPending} onCancel={() => { if (!deletion.isPending) setTarget(undefined) }}
      onOk={() => { if (!deletion.isPending && canDelete(target, projectOf(target))) deletion.mutate(target.file_id) }}>
      <p style={{ overflowWrap: 'anywhere' }}>{target.filename}</p>
      <p>Файл станет недоступен в переписке. Сообщения сохранятся.</p>
      {deletion.isError && <DataState inline kind="error" title="Удаление не подтверждено"
        description="Проверьте библиотеку перед повтором." />}
    </Modal>}
  </>
}

function Personal({ user, tabs }: { user: string, tabs: ReactNode }) {
  const [filters, setFilters] = useState<Filters>({ search: '' })
  const chats = useChatList(user, '')
  const titles = new Map(chats.rows.map(chat => [chat.chat_id, chat.title]))
  const { rows, query } = useFiles(user, filters.id ? { chat_id: filters.id } : undefined)
  if (query.isError) return <FileListFailure query={query} />
  if (chats.isError) return <Failure error={chats.error} busy={chats.isFetching}
    retry={() => chats.isFetchNextPageError ? chats.fetchNextPage() : chats.refetch()} />
  if ((query.isPending && query.errorUpdatedAt) || (chats.isPending && chats.errorUpdatedAt)) {
    return <div className={styles.failure}><Spin delay={150} /></div>
  }
  return <>
    {tabs}
    <LibraryFilters value={filters} change={setFilters}
      options={[...titles].map(([value, label]) => ({ value, label }))}
      loading={chats.isFetching} error={false}
      more={chats.hasNextPage ? () => chats.fetchNextPage() : undefined} />
    <LibraryTable key={filters.id ?? ''} user={user} filters={filters} rows={rows} query={query}
      titles={titles} />
  </>
}

function Projects({ user, tabs }: { user: string, tabs: ReactNode }) {
  const [filters, setFilters] = useState<Filters>({ search: '' })
  const directory = useInfiniteQuery({
    queryKey: ['fileLists', user, 'projects'], gcTime: 0, retry: false,
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => filesApi.projects(pageParam, signal),
    getNextPageParam: nextFileCursor,
  })
  const projects = directory.data?.pages.flatMap(page => page.items) ?? []
  const selected = filters.id ? projects.filter(p => p.project_id === filters.id) : projects
  const byId = new Map(selected.map(p => [p.project_id, p]))
  const query = useInfiniteQuery({
    queryKey: ['fileLists', user, 'project-files', filters.id ?? null],
    enabled: directory.isSuccess && selected.length > 0,
    initialPageParam: undefined as ReturnType<typeof nextBatch>,
    queryFn: ({ pageParam, signal }) => fetchBatch(pageParam ?? nextBatch(selected, []) ?? [], signal),
    getNextPageParam: (_, pages) => nextBatch(selected, pages),
    retry: false, gcTime: 0,
  })
  const { rows, revoked } = projectRows(selected, query.data?.pages ?? [])
  const moreProjects = directory.hasNextPage ? () => directory.fetchNextPage({ cancelRefetch: false }) : undefined
  if (directory.isError) return <Failure error={directory.error} busy={directory.isFetching}
    retry={() => directory.isFetchNextPageError && moreProjects ? moreProjects() : directory.refetch()} />
  if (query.isError && selected.length) return <FileListFailure query={query} />
  if (selected.length && revoked.size === selected.length) {
    return <DataState kind="denied" busy={query.isFetching} retryDenied retry={() => void query.refetch()} />
  }
  if ((directory.isPending && directory.errorUpdatedAt) || (selected.length > 0 && query.isPending && query.errorUpdatedAt)) {
    return <div className={styles.failure}><Spin delay={150} /></div>
  }
  return <>
    {tabs}
    <LibraryFilters projects value={filters} change={setFilters}
      options={projects.filter(p => !revoked.has(p.project_id)).map(p => ({ label: p.title, value: p.project_id }))}
      loading={directory.isFetching} error={false} more={moreProjects} />
    {revoked.size > 0 && <div role="status" className={styles.progress}>Доступ к части проектов утрачен.</div>}
    {directory.isPending ? <div className={styles.failure}><Spin delay={150} /></div> : !selected.length ?
      <DataState kind={filters.id ? 'denied' : 'empty'}
      title={filters.id ? 'Проект недоступен' : 'Нет доступных проектов'}>
      {moreProjects && <Button loading={directory.isFetching} onClick={moreProjects}>Ещё проекты</Button>}
    </DataState> : <LibraryTable key={filters.id ?? ''} user={user} filters={filters} rows={rows} query={query}
      projects={byId} moreProjects={!filters.id ? moreProjects : undefined} directoryBusy={directory.isFetching}
      incomplete={revoked.size > 0} />}
  </>
}

export function FileLibrary({ user, knowledge: Knowledge }: {
  user: string
  knowledge?: ComponentType<{ user: string, tabs?: ReactNode }>
}) {
  const [tab, setTab] = useState('personal')
  const tabs = <Tabs activeKey={tab} onChange={setTab} items={[
    { key: 'personal', label: 'Личные файлы' }, { key: 'projects', label: 'Файлы проектов' },
    { key: 'knowledge', label: 'База знаний' },
  ]} />
  return <section className={styles.library} aria-label="Файловая библиотека">
    {tab === 'knowledge' ? (Knowledge ? <Knowledge user={user} tabs={tabs} /> :
      <>{tabs}<DataState kind="empty" title="Просмотр корпоративных документов пока не подключён" /></>) :
      tab === 'projects' ? <Projects user={user} tabs={tabs} /> : <Personal user={user} tabs={tabs} />}
  </section>
}
