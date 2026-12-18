import { LoadError } from '../../../app/components/LoadError'
import { denied } from '../model/useFileInfo'
import { useState, type ComponentType } from 'react'
import { Button, Empty, Grid, Modal, Spin, Table, Tabs } from 'antd'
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

function Failure({ error, retry }: { error: unknown, retry: () => void }) {
  return <div className={styles.failure}>
    <LoadError denied={denied(error)} title={denied(error) ? 'Раздел недоступен' : 'Не удалось получить данные'}
      description={denied(error) ? 'Нет доступа к запрошенным данным.' : undefined} retry={retry} />
  </div>
}

function LibraryTable({ user, filters, rows, query, titles, projects, moreProjects, directoryBusy, incomplete }: {
  user: string, filters: Filters, rows: Map<string, FileInfo>, titles?: Map<string, string>,
  projects?: Map<string, Project>, moreProjects?: () => void, directoryBusy?: boolean, incomplete?: boolean,
  query: Pick<ReturnType<typeof useFiles>['query'], 'isPending' | 'isError' | 'error' | 'hasNextPage' | 'isFetching'
    | 'isFetchNextPageError'> & { refetch: () => unknown, fetchNextPage: (options: { cancelRefetch: boolean }) => unknown }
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
  if (query.isError) return <Failure error={query.error} retry={() => query.isFetchNextPageError ? load() : query.refetch()} />
  const scope = (file: FileInfo) => projectOf(file)?.title ??
    (file.scope.chat_id ? titles?.get(file.scope.chat_id) ?? file.scope.chat_id : 'Личные файлы')
  const empty = search && more ? 'На просмотренных страницах совпадений нет' :
    incomplete ? 'В доступных проектах совпадений нет' :
    search || filters.id ? 'Файлы не найдены' : projects ? 'В проектах пока нет файлов' : 'В личной библиотеке пока нет файлов'
  return <>
    {deletion.isError && !target && <LoadError compact denied title="Файл недоступен" description="Файл удалён или у вас нет права его удалить." />}
    <div className={styles.table}>
      <Table<FileInfo> tableLayout="fixed" rowKey="file_id" dataSource={page.items} pagination={false}
        size="small" locale={{ emptyText: <Empty image={Empty.PRESENTED_IMAGE_SIMPLE}
          description={empty} /> }}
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
      {deletion.isError && <LoadError compact title="Удаление не подтверждено" description="Проверьте библиотеку перед повтором." />}
    </Modal>}
  </>
}

function Personal({ user }: { user: string }) {
  const [filters, setFilters] = useState<Filters>({ search: '' })
  const chats = useChatList(user, '')
  const titles = new Map(chats.rows.map(chat => [chat.chat_id, chat.title]))
  const { rows, query } = useFiles(user, filters.id ? { chat_id: filters.id } : undefined)
  return <>
    <LibraryFilters value={filters} change={setFilters}
      options={[...titles].map(([value, label]) => ({ value, label }))}
      loading={chats.isFetching} error={chats.isError}
      more={chats.isError ? () => chats.refetch() : chats.hasNextPage ? () => chats.fetchNextPage() : undefined} />
    <LibraryTable key={filters.id ?? ''} user={user} filters={filters} rows={rows} query={query}
      titles={titles} />
  </>
}

function Projects({ user }: { user: string }) {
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
  if (directory.isPending) return <Spin delay={150} />
  if (directory.isError) return <Failure error={directory.error} retry={() => directory.refetch()} />
  const { rows, revoked } = projectRows(selected, query.data?.pages ?? [])
  const moreProjects = directory.hasNextPage ? () => directory.fetchNextPage({ cancelRefetch: false }) : undefined
  return <>
    <LibraryFilters projects value={filters} change={setFilters}
      options={projects.filter(p => !revoked.has(p.project_id)).map(p => ({ label: p.title, value: p.project_id }))}
      loading={directory.isFetching} error={false} more={moreProjects} />
    {revoked.size > 0 && <div role="status" className={styles.progress}>Доступ к части проектов утрачен.</div>}
    {!selected.length ? <Empty description={filters.id ? 'Проект недоступен' : 'Нет доступных проектов'}>
      {moreProjects && <Button loading={directory.isFetching} onClick={moreProjects}>Ещё проекты</Button>}
    </Empty> : <LibraryTable key={filters.id ?? ''} user={user} filters={filters} rows={rows} query={query}
      projects={byId} moreProjects={!filters.id ? moreProjects : undefined} directoryBusy={directory.isFetching}
      incomplete={revoked.size > 0} />}
  </>
}

export function FileLibrary({ user, knowledge: Knowledge }: {
  user: string
  knowledge?: ComponentType<{ user: string }>
}) {
  const [tab, setTab] = useState('personal')
  return <section className={styles.library} aria-label="Файловая библиотека">
    <Tabs activeKey={tab} onChange={setTab} items={[
      { key: 'personal', label: 'Личные файлы' }, { key: 'projects', label: 'Файлы проектов' },
      { key: 'knowledge', label: 'База знаний' },
    ]} />
    {tab === 'knowledge' ? (Knowledge ? <Knowledge user={user} /> :
      <Empty className={styles.failure} image={Empty.PRESENTED_IMAGE_SIMPLE}
        description="Просмотр корпоративных документов пока не подключён" />) :
      tab === 'projects' ? <Projects user={user} /> : <Personal user={user} />}
  </section>
}
