import { ArrowRightOutlined, NodeIndexOutlined } from '@ant-design/icons'
import { Button, Layout, theme } from 'antd'
import { useNavigate } from 'react-router'
import styles from './NotFoundPage.module.css'

export function NotFoundPage() {
  const { token } = theme.useToken()
  const navigate = useNavigate()

  return <Layout className={styles.page}>
    <Layout.Header className={styles.header} style={{ borderColor: token.colorBorderSecondary }}>
      <NodeIndexOutlined className={styles.logo} aria-hidden="true"
        style={{ background: token.colorPrimary, color: token.colorWhite }} />
      <strong>ИИ Шлюз</strong>
    </Layout.Header>
    <Layout.Content className={styles.content}>
      <div className={styles.message}>
        <span className={styles.code} style={{ color: token.colorPrimary }}>404</span>
        <div className={styles.copy} style={{ borderColor: token.colorBorderSecondary }}>
          <h1>Страница не найдена</h1>
          <p style={{ color: token.colorTextSecondary }}>Проверьте адрес или вернитесь к работе</p>
          <Button type="primary" icon={<ArrowRightOutlined />} iconPlacement="end"
            onClick={() => navigate('/', { replace: true })}>В рабочую область</Button>
        </div>
      </div>
    </Layout.Content>
  </Layout>
}
