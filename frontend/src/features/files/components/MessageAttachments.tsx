import scroll from '../../chats/components/ChatScrollbar.module.css'
import { FileName } from './AttachmentCard'
import { LoadError } from '../../../app/components/LoadError'
import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Button, Modal, Spin } from 'antd'
import { DownloadOutlined, EyeOutlined } from '@ant-design/icons'
import { filesApi, type FileInfo } from '../api/filesApi'
import { denied, useFileInfo } from '../model/useFileInfo'
import { extension, processing } from '../lib/files'
import { AttachmentCard } from './AttachmentCard'
import styles from './Attachments.module.css'

export function HistoryFile({ user, chat, id, tracking }: {
  user: string, chat: string, id: string, tracking: boolean
}) {
  const query = useFileInfo(user, chat, id, tracking)
  const info = query.data
  if (denied(query.error)) return <span className={styles.card}>Файл недоступен</span>
  if (query.isError) return <Button onClick={() => query.refetch()}>Повторить загрузку сведений</Button>
  if (!info) return <span className={styles.card}><Spin size="small" delay={150} /> Получаем файл…</span>
  return <AttachmentCard name={info.filename} size={info.size_bytes} status={processing(info)}
    error={info.text_status === 'failed' || info.index_status === 'failed'}>
    <FileActions info={info} user={user} />
  </AttachmentCard>
}

export function FileActions({ info, user, previewOnly, original }: {
  info: FileInfo, user: string, previewOnly?: boolean,
  original?: { download: typeof filesApi.download, onUnavailable: () => void }
}) {
  const client = useQueryClient()
  const id = info.file_id
  const [visible, setVisible] = useState(false)
  const [preview, setPreview] = useState<string>()
  const [failure, setFailure] = useState<unknown>()
  const [loading, setLoading] = useState(false)
  const request = useRef<AbortController | null>(null)
  useEffect(() => () => request.current?.abort(), [])
  const name = info.filename
  function close() {
    request.current?.abort()
    request.current = null
    setLoading(false)
    setVisible(false)
    setPreview(undefined)
    setFailure(undefined)
  }
  async function open(read: boolean) {
    if (request.current) return
    const controller = new AbortController()
    request.current = controller
    setLoading(true)
    setFailure(undefined)
    try {
      if (read) {
        setVisible(true)
        const text = await filesApi.preview(id, controller.signal)
        if (!controller.signal.aborted) setPreview(text)
      } else {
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
        if (denied(error)) {
          setPreview(undefined)
          if (original) original.onUnavailable()
          else {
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
    {!visible && !!failure && <small className={styles.error}>{denied(failure) ? 'Файл недоступен' : 'Ошибка получения'}</small>}
    {!original && ['txt', 'md'].includes(extension(name)) &&
      <Button title="Открыть для чтения" className={styles.read} type="text" size="small" icon={<EyeOutlined />} disabled={loading}
        aria-label={'Открыть ' + name} onClick={() => open(true)} />}
    {!previewOnly && <Button title="Скачать оригинал" type="text" size="small" icon={<DownloadOutlined />} disabled={loading}
      aria-label={'Скачать ' + name} onClick={() => open(false)} />}
    {visible && <Modal open centered className={styles.dialog} width={680} title={<FileName name={name} />}
      onCancel={close} footer={<>
        <Button onClick={close}>Закрыть</Button>
        {!denied(failure) && <Button type="primary" icon={<DownloadOutlined />} disabled={loading}
          onClick={() => open(false)}>Скачать оригинал</Button>}
      </>}>
      {loading && preview === undefined ? <div className={styles.failure}><Spin aria-label="Загрузка файла" /></div> :
        !!failure && <LoadError denied={denied(failure)}
          title={denied(failure) ? 'Файл недоступен' : preview === undefined ? 'Не удалось открыть файл' : 'Не удалось скачать файл'}
          description={denied(failure) ? 'Файл удалён или доступ к нему закрыт.' : undefined}
          retry={() => open(preview === undefined)} />}
      {preview !== undefined && <pre tabIndex={0} className={styles.preview + ' ' + scroll.scrollbar}>{preview}</pre>}
    </Modal>}
  </>
}

export function MessageAttachments({ user, chat, ids, tracking }: {
  user: string, chat: string, ids: string[], tracking: boolean
}) {
  return <div className={styles.list}>
    {ids.map(id => <HistoryFile key={id} id={id} chat={chat} user={user} tracking={tracking} />)}
  </div>
}
