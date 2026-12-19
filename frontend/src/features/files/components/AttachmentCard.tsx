import type { ReactNode } from 'react'
import { FileExcelOutlined, FileImageOutlined, FileMarkdownOutlined, FilePdfOutlined,
  FileTextOutlined, FileWordOutlined, LoadingOutlined } from '@ant-design/icons'
import { extension, formatSize } from '../lib/files'
import styles from './Attachments.module.css'

export function fileIcon(name: string) {
  switch (extension(name)) {
    case 'md': return FileMarkdownOutlined
    case 'pdf': return FilePdfOutlined
    case 'docx': return FileWordOutlined
    case 'xlsx': case 'csv': return FileExcelOutlined
    case 'png': case 'jpg': case 'jpeg': return FileImageOutlined
    default: return FileTextOutlined
  }
}

export function FileName({ name }: { name: string }) {
  const split = name.lastIndexOf('.')
  return <span className={styles.fileName} title={name}>
    <span>{split > 0 ? name.slice(0, split) : name}</span>
    {split > 0 && <span>{name.slice(split)}</span>}
  </span>
}

export function AttachmentCard({ name, size, statuses, busy, error, statusBelow, children }: {
  name: string, size: number, statuses: readonly string[], busy?: boolean, error?: boolean,
  statusBelow?: boolean, children?: ReactNode
}) {
  const Icon = busy ? LoadingOutlined : fileIcon(name)
  const statusLine = <div className={styles.fileStatuses}>
    {statuses.map((status, index) => <small key={index} className={error ? styles.error : undefined}>{status}</small>)}
  </div>
  const file = <>
    <Icon className={styles.icon} />
    <div className={styles.details}>
      <strong><FileName name={name} /></strong>
      <small>{formatSize(size)}</small>
      {!statusBelow && statusLine}
    </div>
    {children}
  </>
  return <div className={styles.card} title={statusBelow ? name : undefined}>
    {statusBelow ? <><div className={styles.cardMain}>{file}</div>{statusLine}</> : file}
  </div>
}
