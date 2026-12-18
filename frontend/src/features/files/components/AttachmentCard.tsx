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

export function AttachmentCard({ name, size, status, busy, error, children }: {
  name: string, size: number, status: string, busy?: boolean, error?: boolean, children?: ReactNode
}) {
  const Icon = busy ? LoadingOutlined : fileIcon(name)
  return <div className={styles.card}>
    <Icon className={styles.icon} />
    <div className={styles.details}>
      <strong><FileName name={name} /></strong>
      <small className={error ? styles.error : undefined}>{formatSize(size)} · {status}</small>
    </div>
    {children}
  </div>
}
