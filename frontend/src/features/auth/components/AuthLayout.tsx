import { NodeIndexOutlined } from '@ant-design/icons'
import { ConfigProvider, theme } from 'antd'
import { Outlet } from 'react-router'
import { navigation } from '../../../app/theme/theme'
import styles from './auth.module.css'

export function AuthLayout() {
  const { token } = theme.useToken()
  return (
    <main className={styles.layout} style={{ background: token.colorBgContainer }}>
      <aside style={{ background: navigation }}>
        <strong><NodeIndexOutlined style={{ background: token.colorPrimary }} />ИИ Шлюз</strong>
        <div>Рабочее<br />пространство<br />для команды</div>
        <p style={{ color: token.colorTextSecondary }}>Единый вход для сотрудников<br />и администраторов.</p>
      </aside>
      <section>
        <ConfigProvider theme={{ token: {
          colorLink: token.colorPrimary, colorTextPlaceholder: '#766B83', colorBorder: '#AFA1BC',
        } }}>
          <Outlet />
        </ConfigProvider>
      </section>
    </main>
  )
}
