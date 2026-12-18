import { useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { Button, Dropdown, Layout, Menu, theme } from 'antd'
import { DownOutlined, MenuFoldOutlined, MenuUnfoldOutlined, SwapOutlined } from '@ant-design/icons'
import { Link, Outlet, useLocation, useNavigate } from 'react-router'
import { isChatPath, type Cabinet, type Section } from '../router/navigation'
import { sidebar } from '../theme/theme'
import scroll from '../../features/chats/components/ChatScrollbar.module.css'
import { UserMenu, type UserInfo } from './UserMenu'
import styles from './AppLayout.module.css'

interface LayoutProps {
  children?: ReactNode
  cabinet: Cabinet
  cabinets: Cabinet[]
  user: UserInfo
  pageTitle?: string
  sectionPanel?: ReactNode
  /** Bell and unread badge supplied by the notifications module for any authenticated role. */
  notifications?: ReactNode
  headerExtra?: ReactNode
  responsiveMenu?: boolean
}

function menuLinks(sections: Section[], currentPath: string) {
  return sections.map(({ path, title, icon: Icon }) => ({
    key: path, title,
    className: title.length > 20 ? styles.longLabel : undefined,
    icon: <Icon />,
    label: <Link to={path} aria-current={path === currentPath ? 'page' : undefined}>{title}</Link>,
  }))
}

export function AppLayout({
  children, cabinet, cabinets, user, pageTitle, sectionPanel, notifications, headerExtra, responsiveMenu,
}: LayoutProps) {
  const { sections } = cabinet
  const navigate = useNavigate()
  const [collapsed, setCollapsed] = useState(false)
  const { token } = theme.useToken()
  const pathname = useLocation().pathname.replace(/\/$/, '')
  const content = useRef<HTMLElement>(null)
  useLayoutEffect(() => { content.current?.scrollTo(0, 0) }, [pathname])
  const path = isChatPath(pathname) ? '/chats' : pathname
  const current = sections.find(section => section.path === path)
  const toggle = collapsed ? 'Развернуть меню' : 'Свернуть меню'
  const items = !collapsed && cabinet.groups ? cabinet.groups.map(group => ({
    type: 'group' as const, key: group.title, label: group.title, children: menuLinks(group.sections, path),
  })) : menuLinks(sections, path)

  return (
    <Layout className={styles.shell} style={{ borderColor: token.colorBorderSecondary }}>
      <Layout.Sider {...sidebar} collapsed={collapsed} className={styles.sidebar}
        breakpoint={responsiveMenu ? 'md' : undefined} onCollapse={setCollapsed}>
        <div className={styles.brand}>
          {!collapsed && <strong>ИИ Шлюз</strong>}
          <Button
            aria-label={toggle}
            aria-expanded={!collapsed}
            icon={collapsed ? <MenuUnfoldOutlined /> : <MenuFoldOutlined />}
            onClick={() => setCollapsed(!collapsed)}
          />
        </div>
        {cabinets.length > 1 && (
          <div className={styles.switcher}>
            <Dropdown trigger={['click']} menu={{
              selectable: true,
              selectedKeys: [cabinet.home],
              items: cabinets.map(item => ({ key: item.home, label: <span>{item.title}</span> })),
              onClick: ({ key }) => {
                if (key !== cabinet.home) void navigate(key)
              },
            }}>
              <Button
                block={!collapsed}
                className={collapsed ? undefined : styles.switchButton}
                aria-label={`Сменить кабинет: ${cabinet.title}`}
                title={cabinet.title}
                icon={collapsed ? <SwapOutlined /> : undefined}
              >
                {!collapsed && <span className={styles.switchLabel}>{cabinet.title}</span>}
                {!collapsed && <DownOutlined />}
              </Button>
            </Dropdown>
          </div>
        )}
        <nav className={scroll.scrollbar} aria-label="Основная навигация">
          <Menu
            mode="inline"
            inlineIndent={10}
            selectedKeys={[path]}
            items={items}
          />
        </nav>
      </Layout.Sider>
      {sectionPanel}
      <Layout className={styles.workspace}>
        <Layout.Header className={styles.header}>
          <h1 title={pageTitle}>{pageTitle ?? current?.title}</h1>
          {headerExtra}
          {notifications}
          <UserMenu user={user} />
        </Layout.Header>
        <Layout.Content ref={content} className={`${styles.content} ${scroll.scrollbar}`}>
          {children ?? <Outlet />}
        </Layout.Content>
      </Layout>
    </Layout>
  )
}
