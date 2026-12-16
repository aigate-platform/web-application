import { useState, type ReactNode } from 'react'
import { Button, Layout, Menu, theme } from 'antd'
import { MenuFoldOutlined, MenuUnfoldOutlined } from '@ant-design/icons'
import { Link, Outlet, useLocation } from 'react-router'
import type { Section } from '../router/navigation'
import { sidebar } from '../theme/theme'
import { UserMenu, type UserInfo } from './UserMenu'
import styles from './AppLayout.module.css'

interface LayoutProps {
  sections: Section[]
  user: UserInfo
  sectionPanel?: ReactNode
  notifications?: ReactNode
  headerExtra?: ReactNode
  linkSearch?: string
}

export function AppLayout({
  sections, user, sectionPanel, notifications, headerExtra, linkSearch,
}: LayoutProps) {
  const [collapsed, setCollapsed] = useState(false)
  const { token } = theme.useToken()
  const path = useLocation().pathname.replace(/\/$/, '')
  const current = sections.find(section => section.path === path)
  const toggle = collapsed ? 'Развернуть меню' : 'Свернуть меню'

  return (
    <Layout className={styles.shell} style={{ borderColor: token.colorBorderSecondary }}>
      <Layout.Sider {...sidebar} collapsed={collapsed} className={styles.sidebar}>
        <div className={styles.brand}>
          {!collapsed && <strong>ИИ Шлюз</strong>}
          <Button
            aria-label={toggle}
            aria-expanded={!collapsed}
            icon={collapsed ? <MenuUnfoldOutlined /> : <MenuFoldOutlined />}
            onClick={() => setCollapsed(!collapsed)}
          />
        </div>
        <nav aria-label="Основная навигация">
          <Menu
            mode="inline"
            inlineIndent={10}
            selectedKeys={[path]}
            items={sections.map(({ path: key, title, icon: Icon }) => ({
              key, title,
              className: title.length > 20 ? styles.longLabel : undefined,
              icon: <Icon />,
              label: <Link to={{ pathname: key, search: linkSearch }}
                aria-current={key === path ? 'page' : undefined}>{title}</Link>,
            }))}
          />
        </nav>
      </Layout.Sider>
      {sectionPanel}
      <Layout className={styles.workspace}>
        <Layout.Header className={styles.header}>
          <h1>{current?.title}</h1>
          {headerExtra}
          {notifications}
          <UserMenu user={user} />
        </Layout.Header>
        <Layout.Content className={styles.content}>
          <Outlet />
        </Layout.Content>
      </Layout>
    </Layout>
  )
}
