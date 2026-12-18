import { UploadOutlined } from '@ant-design/icons'
import scroll from '../../chats/components/ChatScrollbar.module.css'
import { LoadError } from '../../../app/components/LoadError'
import { denied } from '../model/useFileInfo'
import { useState } from 'react'
import { Button, Checkbox, Empty, Modal, Spin } from 'antd'
import { useFiles } from '../model/useFiles'
import { useFilePages } from '../model/useFilePages'
import { matchesName } from '../model/library'
import type { FileInfo } from '../api/filesApi'
import { fileIcon, FileName } from './AttachmentCard'
import { FilePager } from './FilePager'
import { LibrarySearch } from './LibraryFilters'
import { formatSize } from '../lib/files'
import styles from './Attachments.module.css'

export function FilePicker({ user, chat, project, attached, remaining, attach, close, upload }: {
  upload: () => void
  user: string, chat: string, project?: string | null, attached: string[], remaining: number,
  attach: (files: FileInfo[]) => boolean, close: () => void
}) {
  const scope = !chat ? null : project ? { project_id: project } : { chat_id: chat }
  const { query, rows } = useFiles(user, scope)
  const [picked, setPicked] = useState<string[]>([])
  const [search, setSearch] = useState('')
  const [changed, setChanged] = useState(false)
  const selected = picked.flatMap(id => rows.get(id) ?? [])
  const load = () => query.fetchNextPage({ cancelRefetch: false })
  const page = useFilePages([...rows.values()].filter(file => matchesName(file.filename, search)), {
    search: search.trim(), more: query.hasNextPage, busy: query.isFetching, failed: query.isError, load,
  })
  return <Modal open centered className={styles.dialog} title="Выбрать из библиотеки" onCancel={close}
    footer={<div className={styles.pickerFooter}>
      <span aria-live="polite">Выбрано {selected.length} из {Math.max(0, remaining)}</span>
      <Button onClick={close}>Отмена</Button>
      <Button type="primary" disabled={query.isError || !selected.length || selected.length > remaining}
        onClick={() => attach(selected) ? close() : setChanged(true)}>Прикрепить</Button>
    </div>}>
    <div className={styles.subtitle}>{project ? 'Выберите файлы этого проекта.' : 'Выберите файлы из текущего чата.'}</div>
    <div className={styles.controls}><LibrarySearch value={search} change={setSearch} /></div>
    {changed && <LoadError compact title="Не удалось прикрепить файлы" description="Проверьте доступность файлов и количество вложений." />}
    {scope !== null && query.isPending ? <Spin /> : query.isError ?
      <LoadError denied={denied(query.error)} title={denied(query.error) ? 'Файлы недоступны' : 'Не удалось получить файлы'}
        description={denied(query.error) ? 'Нет доступа к файлам в этой области.' : undefined}
        retry={() => query.isFetchNextPageError ? load() : query.refetch()} /> :
      <><div key={page.index + ':' + search.trim()} className={styles.picker + ' ' + scroll.scrollbar}>
        {!rows.size && !query.hasNextPage && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE}
          description={project ? 'В этом проекте пока нет доступных файлов' : 'В этом чате пока нет доступных файлов'}>
          <Button icon={<UploadOutlined />} onClick={upload}>Загрузить с компьютера</Button>
        </Empty>}
        {!!rows.size && !page.items.length && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE}
          description={query.hasNextPage ? 'На просмотренных страницах совпадений нет' : 'Файлы не найдены'} />}
        {page.items.map(file => {
          const id = file.file_id
          const Icon = fileIcon(file.filename)
          const included = attached.includes(id)
          const checked = picked.includes(id)
          return <Checkbox className={checked ? styles.selected : undefined} key={id} checked={checked || included} disabled={included || (!checked && picked.length >= remaining)}
            onChange={() => setPicked(checked ? picked.filter(key => key !== id) : [...picked, id])}>
            <Icon className={styles.icon} /> <FileName name={file.filename} />
            <small>{formatSize(file.size_bytes)}</small>
          </Checkbox>
        })}
      </div><FilePager {...page} /></>}
  </Modal>
}
