import { FileActions } from './MessageAttachments'
import { useFileInfo, denied } from '../model/useFileInfo'
import { FilePicker } from './FilePicker'
import { Button, Dropdown } from 'antd'
import { CloseOutlined, UploadOutlined, FolderOpenOutlined, PaperClipOutlined, ReloadOutlined } from '@ant-design/icons'
import { useEffect, useRef, useState } from 'react'
import type { FileInfo, Settings } from '../api/filesApi'
import { processing } from '../lib/files'
import type { Attachment } from '../model/attachmentDrafts'
import { AttachmentCard } from './AttachmentCard'
import styles from './Attachments.module.css'

export function FilePickerButton({ settings, disabled, add, chat, project, user, attached, count, attach }: {
  chat: string, user: string, project?: string | null, attached: string[], count: number,
  attach: (files: FileInfo[]) => boolean
  settings?: Settings, disabled: boolean, add: (files: File[]) => void
}) {
  const [open, setOpen] = useState(false)
  const input = useRef<HTMLInputElement>(null)
  const canOpenLibrary = !!chat || !project
  return <>
    <input hidden ref={input} type="file" multiple disabled={disabled || !settings}
      accept={settings?.supported_extensions.map(ext => '.' + ext).join(',')}
      onChange={event => {
        add(Array.from(event.target.files ?? []))
        event.target.value = ''
      }} />
    <Dropdown classNames={{ root: styles.menu }} trigger={['click']} disabled={disabled || !settings} menu={{ items: [
      { key: 'upload', icon: <UploadOutlined />, label: 'Загрузить с компьютера', onClick: () => input.current?.click() },
      { key: 'library', icon: <FolderOpenOutlined />, label: 'Выбрать из библиотеки', disabled: !canOpenLibrary, onClick: () => setOpen(true) },
    ] }}>
      <Button aria-label="Прикрепить файлы" title="Прикрепить файлы" disabled={disabled || !settings}
        type="text" icon={<PaperClipOutlined />} />
    </Dropdown>
    {open && settings && canOpenLibrary && !disabled && <FilePicker chat={chat} project={project} user={user}
      remaining={settings.file_limits.max_attachments - count} attached={attached} attach={attach} close={() => setOpen(false)}
      upload={() => { setOpen(false); input.current?.click() }} />}
  </>
}

function DraftAttachment({ user, chat, item, disabled, remove, retry }: {
  user: string, chat: string, item: Attachment, disabled: boolean, remove: () => void, retry: () => void
}) {
  const query = useFileInfo(user, chat, item.info?.file_id, false, item.info)
  useEffect(() => {
    if (denied(query.error) && !disabled) remove()
  }, [query.error, disabled, remove])
  const current = query.data ?? item.info
  const file = item.file
  const name = current?.filename ?? file?.name
  if (!name) return null
  const close = <Button size="small" type="text" icon={<CloseOutlined />} disabled={disabled}
    aria-label={'Убрать ' + name} onClick={remove} />
  if (denied(query.error)) return <div className={styles.card}>Файл недоступен{close}</div>
  const statuses = current ? processing(current) :
    [item.error ?? (!chat ? 'В черновике' : item.controller ? 'Загрузка…' : 'В очереди')]
  const error = current ? current.text_status === 'failed' || current.index_status === 'failed' : !!item.error
  return <AttachmentCard name={name} size={current?.size_bytes ?? file?.size ?? 0}
    statuses={statuses} busy={!!item.controller} error={error}>
    {current ? <FileActions user={user} info={current} previewOnly /> : file && <FileActions file={file} />}
    {!current && item.error && <Button size="small" type="text" icon={<ReloadOutlined />} disabled={disabled}
      aria-label={'Повторить загрузку ' + name} onClick={retry} />}
    {close}
  </AttachmentCard>
}

export function AttachmentList({ user, chat, items, disabled, remove, retry }: {
  items: Attachment[], user: string, chat: string, disabled: boolean,
  remove: (item: Attachment) => void, retry: (item: Attachment) => void
}) {
  if (!items.length) return null
  return <div className={styles.list + ' ' + styles.draft} aria-label="Вложения черновика">
    {items.map(item => <DraftAttachment key={item.key} user={user} chat={chat} item={item}
      disabled={disabled} remove={() => remove(item)} retry={() => retry(item)} />)}
  </div>
}
