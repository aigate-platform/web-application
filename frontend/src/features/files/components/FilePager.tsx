import { LeftOutlined, RightOutlined } from '@ant-design/icons'
import { Button } from 'antd'
import type { useFilePages } from '../model/useFilePages'
import styles from './Attachments.module.css'

export function FilePager({ index, hasNext, busy, nextLabel, back, next, label = 'Страницы файлов' }: Pick<ReturnType<typeof useFilePages>,
  'index' | 'hasNext' | 'busy' | 'nextLabel' | 'back' | 'next'
> & { label?: string }) {
  if (!index && !hasNext) return null
  return <nav className={styles.pager} aria-label={label}>
    <Button type="text" size="small" icon={<LeftOutlined />} aria-label="Назад" title="Назад"
      disabled={!index} onClick={back} />
    <span className={styles.pageNumber} role="status" aria-current="page" aria-label={`Страница ${index + 1}`}>
      {index + 1}
    </span>
    <Button type="text" size="small" icon={<RightOutlined />} aria-label={nextLabel} title={nextLabel}
      disabled={!hasNext || busy} onClick={next} />
  </nav>
}
