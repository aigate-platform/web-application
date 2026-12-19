import { useRef, useState } from 'react'
import { Button, Dropdown, theme } from 'antd'
import { useLocation, useNavigate } from 'react-router'
import { LockOutlined, LogoutOutlined, MoreOutlined, UserOutlined } from '@ant-design/icons'
import type { Session } from '../../features/auth/api/authApi'
import { ChangePasswordModal } from '../../features/auth/components/ChangePasswordModal'
import { roleLabels } from '../../features/auth/model/account'
import { useAuth } from '../../features/auth/model/AuthProvider'
import styles from './AppLayout.module.css'

export type UserInfo = Pick<Session['account'], 'display_name' | 'role' | 'login'>

export function UserMenu({ user }: { user: UserInfo }) {
  const { logout } = useAuth()
  const navigate = useNavigate()
  const from = useLocation().pathname.replace(/\/+$/, '')
  const { token } = theme.useToken()
  const [menuOpen, setMenuOpen] = useState(false)
  const [passwordOpen, setPasswordOpen] = useState(false)
  const trigger = useRef<HTMLButtonElement>(null)
  return (
    <>
      <strong className={styles.name} style={{ background: token.colorPrimaryBg }}>
        {user.display_name.split(' ')[0]}
      </strong>
      <Dropdown
        trigger={['click']}
        placement="bottomRight"
        autoFocus
        destroyOnHidden
        open={menuOpen}
        onOpenChange={setMenuOpen}
        menu={{
          className: styles.profileMenu,
          onClick: ({ domEvent }) => {
            domEvent.preventDefault()
            trigger.current?.focus()
          },
          onKeyDown: event => {
            if (event.key !== 'Escape') return
            event.stopPropagation()
            setMenuOpen(false)
            trigger.current?.focus()
          },
          items: [
            { key: 'info', type: 'group', label: (
              <div className={styles.identity} style={{ color: token.colorTextSecondary }}>
                <strong style={{ color: token.colorText }}>{user.display_name}</strong>
                <span>Роль: {roleLabels[user.role]}</span>
                <span>Логин: {user.login}</span>
              </div>
            ) },
            { type: 'divider' },
            {
              key: 'profile', icon: <UserOutlined />, label: 'Мой профиль',
              onClick: () => {
                if (from !== '/profile') void navigate('/profile', { state: { from } })
              },
            },
            {
              key: 'password', icon: <LockOutlined />, label: 'Сменить пароль',
              onClick: () => setPasswordOpen(true),
            },
            { type: 'divider' },
            {
              key: 'logout', icon: <LogoutOutlined />, label: 'Выйти',
              style: { color: token.colorPrimary }, onClick: () => void logout(),
            },
          ],
        }}
      >
        <Button ref={trigger} aria-label="Меню пользователя" aria-haspopup="menu"
          aria-expanded={menuOpen} icon={<MoreOutlined />} />
      </Dropdown>
      <ChangePasswordModal open={passwordOpen} onClose={() => setPasswordOpen(false)} />
    </>
  )
}
