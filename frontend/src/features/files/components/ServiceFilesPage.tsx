import { LeftOutlined } from '@ant-design/icons'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Spin, Table } from 'antd'
import { useState } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../../../api/errors'
import workspace from '../../../app/components/WorkspacePage.module.css'
import detail from '../../../app/components/WorkspaceDetail.module.css'
import { DataState } from '../../../shared/ui/DataState'
import type { FileInfo } from '../api/filesApi'
import { formatSize } from '../lib/files'
import { denied } from '../model/useFileInfo'
import { fileIcon, FileName } from './AttachmentCard'
import fileStyles from './Attachments.module.css'
import { FilePager } from './FilePager'
import { FileProcessingStatus } from './FileProcessingStatus'
import { FileActions } from './MessageAttachments'

const extractionError = 'Не удалось извлечь текст из файла'

interface Props {
  user: string
  queryScope: readonly string[]
  title: string
  paginationLabel: string
  emptyTitle: string
  back: { to: string, label: string }
  list: (cursor: string | undefined, signal: AbortSignal) => Promise<{ items: FileInfo[], next_cursor?: string }>
  download: (fileId: string, signal?: AbortSignal) => Promise<Blob>
  preview: (fileId: string, signal?: AbortSignal) => Promise<string>
}

export function ServiceFilesPage({ user, queryScope, title, paginationLabel, emptyTitle, back, list, download, preview }: Props) {
  const client = useQueryClient()
  const [cursors, setCursors] = useState<string[]>([])
  const cursor = cursors.at(-1)
  const queryKey = [...queryScope, cursor]
  const query = useQuery({
    queryKey,
    queryFn: ({ signal }) => list(cursor, signal),
    gcTime: 0,
  })
  const expired = query.error instanceof ApiError && query.error.status === 410
  const unavailable = expired || denied(query.error)
  const next = query.data?.next_cursor
  const nextCursor = next && !cursors.includes(next) ? next : undefined
  return <section className={`${workspace.page} ${detail.page}`} aria-label={title}>
    <Link className={detail.link} to={back.to}>
      <LeftOutlined /> {back.label}
    </Link>
    {query.isError ? <DataState kind={unavailable ? 'denied' : 'error'}
      title={expired ? 'Срок доступа к файлам истёк' : unavailable ? 'Файлы недоступны' : 'Не удалось загрузить файлы'}
      busy={query.isFetching} retryDenied retry={() => { void query.refetch() }} /> :
      query.isPending ? <div className={detail.loading}><Spin delay={150} aria-label="Загрузка файлов" /></div> : <>
        <div className={fileStyles.table}>
          <Table<FileInfo> tableLayout="fixed" size="small" rowKey="file_id" dataSource={query.data.items}
            pagination={false} scroll={{ x: 660 }}
            locale={{ emptyText: <DataState inline kind="empty" title={emptyTitle} /> }}
            columns={[
              { title: 'Название файла', render: (_, file) => {
                const Icon = fileIcon(file.filename)
                return <div className={fileStyles.name}><Icon className={fileStyles.icon} /><FileName name={file.filename} /></div>
              } },
              { title: 'Размер', width: '12%', render: (_, file) => formatSize(file.size_bytes) },
              { title: 'Извлечение текста', width: '21%', align: 'center', render: (_, file) =>
                <FileProcessingStatus file={file} stage="text_status" errorTooltip={extractionError} /> },
              { title: 'Индексация', width: '17%', align: 'center', render: (_, file) =>
                <FileProcessingStatus file={file} stage="index_status"
                  errorTooltip={file.error_code === 'FILE_EXTRACTION_FAILED' ? extractionError : 'Не удалось проиндексировать файл'} /> },
              { title: 'Действия', width: 104, align: 'center', render: (_, file) =>
                <div className={fileStyles.actions}>
                  <FileActions user={user} info={file} original={{
                    download,
                    preview,
                    onUnavailable: () => { void client.invalidateQueries({ queryKey }) },
                  }} />
                </div> },
            ]} />
        </div>
        <FilePager label={paginationLabel} index={cursors.length} hasNext={!!nextCursor}
          busy={query.isFetching} nextLabel="Вперёд" back={() => setCursors(current => current.slice(0, -1))}
          next={() => { if (nextCursor) setCursors(current => current.includes(nextCursor) ? current : [...current, nextCursor]) }} />
      </>}
  </section>
}
