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

function StoredAttachment({ user, chat, info, disabled, remove }: {
  user: string, chat: string, info: FileInfo, disabled: boolean, remove: () => void
}) {
  const query = useFileInfo(user, chat, info.file_id, false, info)
  useEffect(() => {
    if (denied(query.error) && !disabled) remove()
  }, [query.error, disabled, remove])
  const current = query.data ?? info
  const close = <Button size="small" type="text" icon={<CloseOutlined />} disabled={disabled}
    aria-label={'Убрать ' + current.filename} onClick={remove} />
  if (denied(query.error)) return <div className={styles.card}>Файл недоступен{close}</div>
  return <AttachmentCard name={current.filename} size={current.size_bytes}
    status={processing(current)} error={current.text_status === 'failed' || current.index_status === 'failed'}>
    <FileActions user={user} info={current} previewOnly />
    {close}
  </AttachmentCard>
}

export function AttachmentList({ user, chat, items, disabled, remove, retry }: {
  items: Attachment[], user: string, chat: string, disabled: boolean,
  remove: (item: Attachment) => void, retry: (item: Attachment) => void
}) {
  if (!items.length) return null
  return <div className={styles.list + ' ' + styles.draft} aria-label="Вложения черновика">
    {items.map(item => {
      if (item.info) return <StoredAttachment key={item.key} user={user} chat={chat} info={item.info}
        disabled={disabled} remove={() => remove(item)} />
      const name = item.file!.name
      const status = item.error ?? (!chat ? 'В черновике' : item.controller ? 'Загрузка…' : 'В очереди')
      return <AttachmentCard key={item.key} name={name} size={item.file!.size}
        status={status} busy={!!item.controller} error={!!item.error}>
        {item.error && <Button size="small" type="text" icon={<ReloadOutlined />} disabled={disabled}
          aria-label={'Повторить загрузку ' + name} onClick={() => retry(item)} />}
        <Button size="small" type="text" icon={<CloseOutlined />} disabled={disabled}
          aria-label={'Убрать ' + name} onClick={() => remove(item)} />
      </AttachmentCard>
    })}
  </div>
}
