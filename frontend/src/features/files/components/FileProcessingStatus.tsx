import type { FileInfo } from '../api/filesApi'
import styles from './Attachments.module.css'

const statuses = {
  uploaded: { label: 'Ожидает', tone: 'waiting' },
  not_started: { label: 'Не начата', tone: 'waiting' },
  queued: { label: 'В очереди', tone: 'waiting' },
  processing: { label: 'В работе', tone: 'working' },
  ready: { label: 'Готово', tone: 'ready' },
  indexed: { label: 'Готово', tone: 'ready' },
  failed: { label: 'Ошибка', tone: 'failed' },
}

export function FileProcessingStatus({ file, stage, compact, errorTooltip }: {
  file: FileInfo, stage: 'text_status' | 'index_status', compact?: boolean, errorTooltip?: string,
}) {
  const status = file[stage]
  const { label, tone } = statuses[status]
  const ocr = stage === 'text_status' && status === 'processing' && file.text_stage === 'ocr'
  const detail = status === 'failed' && (file.error_message || file.error_code)
  const tooltip = status === 'failed' && errorTooltip ? file.error_message?.trim() || errorTooltip : undefined
  return <div className={styles.knowledgeStatus}>
    {compact && <span>{stage === 'text_status' ? 'Извлечение' : 'Индексация'}</span>}
    <span className={styles.statusBadge} data-tone={tone} title={tooltip}>{ocr ? 'OCR' : label}</span>
    {!errorTooltip && detail && <small className={styles.statusDetail}>{detail}</small>}
  </div>
}
