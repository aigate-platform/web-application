import { RobotOutlined } from '@ant-design/icons'
import styles from './ChatEmptyState.module.css'

export function ChatEmptyState() {
  return <div className={styles.welcome}>
    <RobotOutlined className={styles.robot} />
    <h2>Чем могу помочь?</h2>
    <p>Задайте вопрос или опишите свою задачу</p>
  </div>
}
