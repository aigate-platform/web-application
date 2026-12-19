import scroll from '../../chats/components/ChatScrollbar.module.css'
import { FileName } from './AttachmentCard'
import { LoadError } from '../../../app/components/LoadError'
import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Button, Modal, Spin } from 'antd'
import { DownloadOutlined, EyeOutlined } from '@ant-design/icons'
import { ApiError } from '../../../api/errors'
import { filesApi, type FileInfo } from '../api/filesApi'
import { denied, useFileInfo } from '../model/useFileInfo'
import { extension, processing } from '../lib/files'
import { AttachmentCard } from './AttachmentCard'
import styles from './Attachments.module.css'

const MarkdownPreview = lazy(() => import('../../../app/components/MarkdownPreview'))

export function HistoryFile({ user, chat, id, tracking }: {
  user: string, chat: string, id: string, tracking: boolean
}) {
  const query = useFileInfo(user, chat, id, tracking)
  const info = query.data
  if (denied(query.error)) return <span className={styles.card}>Файл недоступен</span>
  if (query.isError) return <Button onClick={() => query.refetch()}>Повторить загрузку сведений</Button>
  if (!info) return <span className={styles.card}><Spin size="small" delay={150} /> Получаем файл…</span>
  return <AttachmentCard name={info.filename} size={info.size_bytes} statuses={processing(info)} statusBelow
    error={info.text_status === 'failed' || info.index_status === 'failed'}>
    <FileActions info={info} user={user} readTitle={`Открыть ${info.filename}`} />
  </AttachmentCard>
}

type FileActionsProps = {
  info: FileInfo, user: string, previewOnly?: boolean, readTitle?: string, file?: never,
  original?: { download: typeof filesApi.download, preview?: typeof filesApi.preview, onUnavailable: () => void },
} | { file: File, info?: never, user?: never, previewOnly?: never, readTitle?: never, original?: never }

export function FileActions({ info, file, user, previewOnly, original, readTitle }: FileActionsProps) {
  const client = useQueryClient()
  const id = info?.file_id
  const [visible, setVisible] = useState(false)
  const [preview, setPreview] = useState<string>()
  const [failure, setFailure] = useState<unknown>()
  const [loading, setLoading] = useState(false)
  const request = useRef<AbortController | null>(null)
  useEffect(() => () => request.current?.abort(), [])
  const name = file ? file.name : info.filename
  const ext = extension(name)
  const unavailable = (error: unknown) =>
    denied(error) || (!!original?.preview && error instanceof ApiError && error.status === 410)
  const unsupportedPreview = preview === undefined && !!original?.preview &&
    failure instanceof ApiError && failure.status === 422
  function close() {
    request.current?.abort()
    request.current = null
    setLoading(false)
    setVisible(false)
    setPreview(undefined)
    setFailure(undefined)
  }
  async function open(read: boolean) {
    if (request.current || (!read && !id)) return
    const controller = new AbortController()
    request.current = controller
    setLoading(true)
    setFailure(undefined)
    try {
      if (read) {
        setVisible(true)
        const text = file ? await file.text() : await (original?.preview ?? filesApi.preview)(info.file_id, controller.signal)
        if (!controller.signal.aborted) setPreview(text)
      } else if (id) {
        const blob = await (original?.download ?? filesApi.download)(id, controller.signal)
        if (controller.signal.aborted) return
        const link = document.createElement('a')
        link.href = URL.createObjectURL(blob)
        link.download = name
        link.click()
        setTimeout(() => URL.revokeObjectURL(link.href), 1000)
      }
    } catch (error) {
      if (!controller.signal.aborted) {
        setFailure(error)
        if (unavailable(error)) {
          setPreview(undefined)
          if (original) original.onUnavailable()
          else if (id) {
            void client.invalidateQueries({ queryKey: ['fileLists', user] })
            void client.invalidateQueries({ predicate: q => q.queryKey[0] === 'files' &&
              q.queryKey[1] === user && q.queryKey[3] === id })
          }
        }
      }
    } finally {
      if (request.current === controller) {
        request.current = null
        setLoading(false)
      }
    }
  }
  return <>
    {!visible && !!failure && <small className={styles.error}>{unavailable(failure) ? 'Файл недоступен' : 'Ошибка получения'}</small>}
    {(!original || original.preview) && (ext === 'md' || (!file && ext === 'txt')) &&
      <Button title={readTitle ?? 'Открыть для чтения'} className={styles.read} type="text" size="small" icon={<EyeOutlined />} disabled={loading}
        aria-label={'Открыть ' + name} onClick={() => open(true)} />}
    {!!id && !previewOnly && <Button title="Скачать оригинал" type="text" size="small" icon={<DownloadOutlined />} disabled={loading}
      aria-label={'Скачать ' + name} onClick={() => open(false)} />}
    {visible && <Modal open centered className={styles.dialog} width={680} title={<FileName name={name} />}
      onCancel={close} footer={<>
        <Button onClick={close}>Закрыть</Button>
        {!!id && !unavailable(failure) && <Button type="primary" icon={<DownloadOutlined />} disabled={loading}
          onClick={() => open(false)}>Скачать оригинал</Button>}
      </>}>
      {loading && preview === undefined ? <div className={styles.failure}><Spin aria-label="Загрузка файла" /></div> :
        !!failure && <LoadError denied={unavailable(failure)}
          title={unavailable(failure) ? 'Файл недоступен' : unsupportedPreview ? 'Формат предпросмотра не поддерживается' :
            preview === undefined ? 'Не удалось открыть файл' : 'Не удалось скачать файл'}
          description={unavailable(failure) ? 'Файл удалён или доступ к нему закрыт.' :
            unsupportedPreview ? 'Для чтения скачайте оригинал файла.' : undefined}
          retry={unsupportedPreview ? undefined : () => open(preview === undefined)} />}
      {preview !== undefined && (ext === 'md' ?
        <div tabIndex={0} className={styles.preview + ' ' + scroll.scrollbar}>
          <Suspense fallback={<Spin aria-label="Подготовка предпросмотра Markdown" />}>
            <MarkdownPreview source={preview} linked={!original?.preview} />
          </Suspense>
        </div> : <pre tabIndex={0} className={styles.preview + ' ' + scroll.scrollbar}>{preview}</pre>)}
    </Modal>}
  </>
}

export function MessageAttachments({ user, chat, ids, tracking }: {
  user: string, chat: string, ids: string[], tracking: boolean
}) {
  return <div className={styles.messageList}>
    {ids.map(id => <HistoryFile key={id} id={id} chat={chat} user={user} tracking={tracking} />)}
  </div>
}
