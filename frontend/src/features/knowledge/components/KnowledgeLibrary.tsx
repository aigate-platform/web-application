import { DeleteOutlined, UploadOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient, type InfiniteData } from '@tanstack/react-query'
import { App, Button, Grid, Modal, Spin, Table } from 'antd'
import { useRef, useState, type ReactNode } from 'react'
import { DataState } from '../../../shared/ui/DataState'
import workspace from '../../../app/components/WorkspacePage.module.css'
import { ApiError } from '../../../api/errors'
import { filesApi, type FileInfo } from '../../files/api/filesApi'
import { fileIcon, FileName } from '../../files/components/AttachmentCard'
import { FilePager } from '../../files/components/FilePager'
import { LibrarySearch } from '../../files/components/LibraryFilters'
import { FileActions } from '../../files/components/MessageAttachments'
import styles from '../../files/components/Attachments.module.css'
import { formatSize, uploadError, validateOriginal } from '../../files/lib/files'
import { matchesName } from '../../files/model/library'
import { useFilePages } from '../../files/model/useFilePages'
import { denied } from '../../files/model/useFileInfo'
import { knowledgeApi } from '../api/knowledgeApi'
import { knowledgeListKey, useKnowledge } from '../model/useKnowledge'

const statuses = {
  uploaded: { label: 'Ожидает', tone: 'waiting' },
  not_started: { label: 'Не начата', tone: 'waiting' },
  queued: { label: 'В очереди', tone: 'waiting' },
  processing: { label: 'В работе', tone: 'working' },
  ready: { label: 'Готово', tone: 'ready' },
  indexed: { label: 'Готово', tone: 'ready' },
  failed: { label: 'Ошибка', tone: 'failed' },
}

function Status({ file, stage, compact }: { file: FileInfo, stage: 'text_status' | 'index_status', compact?: boolean }) {
  const status = file[stage]
  const { label, tone } = statuses[status]
  const ocr = stage === 'text_status' && status === 'processing' && file.text_stage === 'ocr'
  const detail = status === 'failed' && (file.error_message || file.error_code)
  return <div className={styles.knowledgeStatus}>
    {compact && <span>{stage === 'text_status' ? 'Извлечение' : 'Индексация'}</span>}
    <span className={styles.statusBadge} data-tone={tone}>{ocr ? 'OCR' : label}</span>
    {detail && <small className={styles.statusDetail}>{detail}</small>}
  </div>
}

function KnowledgeUpload({ user, settings }: { user: string, settings?: Awaited<ReturnType<typeof filesApi.settings>> }) {
  const input = useRef<HTMLInputElement>(null)
  const client = useQueryClient()
  const { message } = App.useApp()
  const [validation, setValidation] = useState<string>()
  const upload = useMutation({
    mutationFn: knowledgeApi.upload, retry: false,
    onSuccess: () => { void message.success('Документ успешно загружен', 3) },
    onSettled: () => client.invalidateQueries({ queryKey: knowledgeListKey(user) }),
  })
  return <>
    <input hidden ref={input} type="file" accept={settings?.supported_extensions.map(ext => '.' + ext).join(',')}
      disabled={!settings || upload.isPending} onChange={event => {
        const file = event.target.files?.[0]
        event.target.value = ''
        if (!file || !settings || upload.isPending) return
        upload.reset()
        const error = validateOriginal(file, settings)
        setValidation(error)
        if (!error) upload.mutate(file)
      }} />
    <Button type="primary" icon={<UploadOutlined />} disabled={!settings}
      loading={upload.isPending} onClick={() => input.current?.click()}>Загрузить документ</Button>
    {(validation || upload.isError) && <div className={workspace.searchFeedback}>
      {validation && <div role="alert" className={styles.error}>{validation}</div>}
      {upload.isError && <DataState inline kind={denied(upload.error) ? 'denied' : 'error'} title="Не удалось загрузить документ"
        description={denied(upload.error) ? 'Загрузка доступна администратору действующей сессии.' : uploadError(upload.error)} />}
    </div>}
  </>
}

type KnowledgePage = Awaited<ReturnType<typeof knowledgeApi.list>>

export function KnowledgeLibrary({ user, admin = false, tabs }: { user: string, admin?: boolean, tabs?: ReactNode }) {
  const client = useQueryClient()
  const { message } = App.useApp()
  const query = useKnowledge(user, admin)
  const settings = useQuery({
    queryKey: ['clientSettings', user],
    queryFn: ({ signal }) => filesApi.settings(signal),
    enabled: admin, staleTime: 60_000, retry: false,
  })
  const wide = Grid.useBreakpoint().md
  const [search, setSearch] = useState('')
  const [target, setTarget] = useState<FileInfo>()
  const listKey = knowledgeListKey(user)
  const deletion = useMutation({
    mutationFn: knowledgeApi.remove, retry: false,
    onSuccess: () => { void message.success('Документ успешно удалён', 3) },
    onSettled: async (_, error, id) => {
      const missing = error instanceof ApiError && error.status === 404
      if (!error || missing) {
        await client.cancelQueries({ queryKey: listKey })
        client.setQueryData<InfiniteData<KnowledgePage>>(listKey, data => data && ({
          ...data, pages: data.pages.map(page => ({ ...page, items: page.items.filter(file => file.file_id !== id) })),
        }))
        setTarget(undefined)
      }
      await client.invalidateQueries({ queryKey: listKey })
    },
  })
  const rows = new Map(query.data?.pages.flatMap(page => page.items).map(file => [file.file_id, file]))
  const files = [...rows.values()].filter(file => matchesName(file.filename, search))
  const searching = !!search.trim()
  const load = () => query.fetchNextPage({ cancelRefetch: false })
  const failed = query.isError ? query : admin && settings.isError ? settings : undefined
  const page = useFilePages(files, { search: search.trim(), more: query.hasNextPage,
    busy: query.isFetching, failed: !!failed, load })
  const libraryClass = `${styles.library} ${styles.knowledge}`
  if (failed) {
    const unavailable = denied(failed.error)
    return <section className={libraryClass} aria-label="База знаний">
      <DataState kind={unavailable ? 'denied' : 'error'}
        title={unavailable ? undefined : query.isError ? 'Не удалось получить документы' : 'Не удалось получить ограничения загрузки'}
        retry={() => { void (query.isFetchNextPageError ? load() : failed.refetch()) }}
        busy={failed.isFetching} retryDenied />
    </section>
  }
  if ((query.isPending && query.errorUpdatedAt) || (admin && settings.isPending && settings.errorUpdatedAt)) {
    return <section className={libraryClass} aria-label="База знаний">
      <div className={styles.failure}><Spin delay={150} /></div>
    </section>
  }
  const searchInput = <LibrarySearch value={search} change={setSearch} />
  const content = <section className={libraryClass} aria-label="База знаний">
    <div className={admin ? workspace.searchToolbar : styles.controls}>
      {admin ? <div className={workspace.searchField}>{searchInput}</div> : searchInput}
      {admin && <KnowledgeUpload user={user} settings={settings.data} />}
    </div>
    {!target && deletion.isError && <DataState inline kind="denied" title="Документ уже недоступен" />}
    {query.isPending ? <div className={styles.failure}><Spin delay={150} /></div> : query.data && <>
      <div className={styles.table + ' ' + styles.knowledgeTable}>
        <Table<FileInfo> tableLayout="fixed" rowKey="file_id" dataSource={page.items} pagination={false}
          size="small" locale={{ emptyText: <DataState inline kind="empty"
            title={searching ? query.hasNextPage ? 'На просмотренных страницах совпадений нет' :
              'Документы не найдены' : 'В базе знаний пока нет документов'} /> }}
          columns={[
            { title: 'Название файла', render: (_, file) => {
              const Icon = fileIcon(file.filename)
              return <>
                <div className={styles.name}><Icon className={styles.icon} /><FileName name={file.filename} /></div>
                {!wide && <small>{formatSize(file.size_bytes)}</small>}
                {!wide && admin && <div className={styles.compactStages}>
                  <Status file={file} stage="text_status" compact />
                  <Status file={file} stage="index_status" compact />
                </div>}
              </>
            } },
            { title: 'Размер', hidden: !wide, width: admin ? '15%' : '20%', render: (_, file) => formatSize(file.size_bytes) },
            { title: 'Извлечение', align: 'center', hidden: !admin || !wide, width: 'var(--file-status-width)',
              render: (_, file) => <Status file={file} stage="text_status" /> },
            { title: 'Индексация', align: 'center', hidden: !admin || !wide, width: 'var(--file-status-width)',
              render: (_, file) => <Status file={file} stage="index_status" /> },
            { title: 'Действия', align: 'center', width: 'var(--file-actions-width)', render: (_, file) =>
              <div className={styles.actions}>
                <FileActions user={user} info={file} original={{ download: knowledgeApi.download, onUnavailable: () => {
                  void client.invalidateQueries({ queryKey: listKey })
                } }} />
                {admin && <Button title="Удалить файл" type="text" size="small" icon={<DeleteOutlined />}
                  aria-label={'Удалить ' + file.filename} onClick={() => { deletion.reset(); setTarget(file) }} />}
              </div> },
          ]} />
      </div>
      {searching && query.hasNextPage && <div className={styles.progress} role="status">
        Поиск по загруженным страницам. Остались непроверенные документы.
      </div>}
      <FilePager {...page} />
    </>}
    {admin && target && <Modal open title="Удалить документ из базы знаний?" okText="Удалить" cancelText="Отмена"
      confirmLoading={deletion.isPending} onCancel={() => { if (!deletion.isPending) { deletion.reset(); setTarget(undefined) } }}
      okButtonProps={{ danger: true, disabled: denied(deletion.error) }}
      onOk={() => { if (!deletion.isPending && !denied(deletion.error)) deletion.mutate(target.file_id) }}>
      <p><FileName name={target.filename} /></p>
      <p>Оригинал станет недоступен сотрудникам, документ будет исключён из поиска по базе знаний.</p>
      {deletion.isError && <DataState inline kind={denied(deletion.error) ? 'denied' : 'error'} title="Удаление не подтверждено"
        description={denied(deletion.error) ? undefined : 'Проверьте список документов перед повтором.'} />}
    </Modal>}
  </section>
  return <>{tabs}{content}</>
}
