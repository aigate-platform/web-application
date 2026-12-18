import { ExclamationCircleOutlined } from '@ant-design/icons'
import { useEffect, useState } from 'react'
import { Spin, theme } from 'antd'
import { Link } from 'react-router'
import { failureText, stages } from '../lib/generation'
import type { Generation } from '../model/generationStore'
import styles from './GenerationFeedback.module.css'

function GenerationProgress({ label, at }: { label: string, at: number }) {
  const [visible, setVisible] = useState(false)
  useEffect(() => {
    const timer = setTimeout(() => setVisible(true), Math.max(0, at - Date.now()))
    return () => clearTimeout(timer)
  }, [at])
  if (!visible) return null
  return <div className={styles.feedback} role="status">
    <strong>ИИ Шлюз</strong>
    <div><Spin size="small" /> {label}</div>
  </div>
}

export function GenerationFeedback({ job, progress, repeat, edit, check }: {
  job: Generation
  progress: boolean
  repeat?: () => void
  edit?: () => void
  check?: () => void
}) {
  const { token } = theme.useToken()
  const { phase, error, status } = job
  if (phase === 'completed' || phase === 'denied') return null
  const working = phase === 'tracking' || phase === 'posting'
  const label = job.offline ? 'Восстанавливаем связь…' :
    status && status !== 'completed' && status !== 'failed' ? stages[status] : 'Обработка запроса…'
  if (working) return progress && job.progressAt !== undefined ?
    <GenerationProgress label={label} at={job.progressAt} /> : null

  const unknown = phase === 'uncertain'
  const quota = error?.code === 'QUOTA_EXCEEDED'
  const title = unknown ? 'Отправка не подтверждена' : quota ? 'Недостаточно токенов' :
    phase === 'busy' ? 'Чат занят' : error?.code === 'PROVIDER_ERROR' ? 'Ошибка провайдера' :
      job.messageId ? 'Не удалось получить ответ' : 'Не удалось отправить сообщение'
  const explanation = unknown ? 'Связь прервалась. Проверьте отправку, чтобы продолжить.' :
    quota ? 'Проверьте остаток токенов, сократите запрос или выберите другую модель.' :
      error && failureText(error)
  const editAction = edit && <button type="button" onClick={edit}>
    {quota || ['NO_ELIGIBLE_MODEL', 'MODEL_UNAVAILABLE', 'CONFIG_CHANGED'].includes(error?.code ?? '')
      ? 'Изменить запрос или модель' : error?.code === 'FILE_EXTRACTION_FAILED' ? 'Изменить вложения' : 'Изменить запрос'}
  </button>
  const retryAction = repeat && <button type="button" onClick={repeat}>
    {unknown ? 'Проверить отправку' : 'Повторить отправку'}
  </button>

  return <div className={styles.error} role="alert" style={{ color: token.colorPrimary }}>
    <ExclamationCircleOutlined className={styles.icon} />
    <div>
      <strong>{title}</strong>
      <div className={styles.description}>{explanation}</div>
      <div className={styles.actions}>
        {quota && <Link to="/usage">Расход и лимиты</Link>}
        {check && <button type="button" onClick={check}>Проверить состояние</button>}
        {quota ? editAction : retryAction}
        {quota ? retryAction : editAction}
      </div>
    </div>
  </div>
}
