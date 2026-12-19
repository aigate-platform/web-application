import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Spin } from 'antd'
import { ApiError } from '../../../api/errors'
import { incidentsPath } from '../../../app/router/navigation'
import { DataState } from '../../../shared/ui/DataState'
import { ServiceChatView } from '../../chats/components/ServiceChatView'
import { serviceAccessLost } from '../../chats/lib/messageHistory'
import { AttachmentCard } from '../../files/components/AttachmentCard'
import { FileActions } from '../../files/components/MessageAttachments'
import fileStyles from '../../files/components/Attachments.module.css'
import type { FileInfo } from '../../files/api/filesApi'
import { processing } from '../../files/lib/files'
import { downloadIncidentFile, getIncidentFiles, previewIncidentFile } from '../api/incidentsApi'
import { useIncidentChat } from '../model/useIncidentChat'

async function loadFiles(id: string, signal: AbortSignal) {
  const visited = new Set<string>()
  const files = new Map<string, FileInfo>()
  let cursor: string | undefined
  do {
    const page = await getIncidentFiles(id, { cursor, signal })
    for (const file of page.items) files.set(file.file_id, file)
    cursor = page.next_cursor
    if (cursor && visited.has(cursor)) throw new ApiError('invalid-response')
    if (cursor) visited.add(cursor)
  } while (cursor)
  return files
}

function IncidentAttachments({ user, id, files }: { user: string, id: string, files: string[] }) {
  const client = useQueryClient()
  const queryKey = ['incidentFiles', user, id]
  const query = useQuery({ queryKey, queryFn: ({ signal }) => loadFiles(id, signal), gcTime: 0, staleTime: Infinity })
  if (query.isError) return <DataState inline compact kind={serviceAccessLost(query.error) ? 'denied' : 'error'}
    title="Вложения недоступны" retryDenied retry={() => { void query.refetch() }} />
  if (query.isPending) return <Spin size="small" delay={150} aria-label="Загрузка вложений" />
  return <div className={fileStyles.messageList}>{files.map(fileId => {
    const info = query.data.get(fileId)
    return info ? <AttachmentCard key={fileId} name={info.filename} size={info.size_bytes}
      statuses={processing(info)} statusBelow error={info.text_status === 'failed' || info.index_status === 'failed'}>
      <FileActions user={user} info={info} original={{
        download: (file, signal) => downloadIncidentFile(id, file, signal),
        preview: (file, signal) => previewIncidentFile(id, file, signal),
        onUnavailable: () => { void client.invalidateQueries({ queryKey }) },
      }} />
    </AttachmentCard> : <span key={fileId} className={fileStyles.card}>Файл недоступен</span>
  })}</div>
}

export function IncidentChatPage({ user, id }: { user: string, id: string }) {
  const { detail, chat, history, messages, highlightId, seeking, loadOlder, retryHistory } = useIncidentChat(user, id)
  const failed = [detail, chat, history].find(query => query.isError)
  return <ServiceChatView user={user} chat={chat.data} messages={messages} highlightId={highlightId}
    back={{ to: incidentsPath + '/' + encodeURIComponent(id), label: 'К инциденту' }}
    pending={detail.isPending || history.isPending} unavailable={detail.data?.chat_available === false}
    failure={failed && { error: failed.error, busy: failed.isFetching,
      retry: failed === history ? retryHistory : () => { void failed.refetch() } }}
    attachments={files => <IncidentAttachments user={user} id={id} files={files} />}
    loadOlder={!seeking && history.hasNextPage ? loadOlder : undefined}
    fetchingOlder={history.isFetchingNextPage || seeking} />
}
