import { Button, Dropdown, theme } from 'antd'
import { useLocation, useNavigate } from 'react-router'
import { UserOutlined, LogoutOutlined, MoreOutlined } from '@ant-design/icons'
import { useAuth } from '../../features/auth/model/AuthProvider'
import styles from './AppLayout.module.css'

export interface UserInfo {
  name: string
  role: string
}

export function UserMenu({ user }: { user: UserInfo }) {
  const { logout } = useAuth()
  const navigate = useNavigate()
  const from = useLocation().pathname.replace(/\/+$/, '')
  const { token } = theme.useToken()
  return (
    <>
      <strong className={styles.name} style={{ background: token.colorPrimaryBg }}>
        {user.name.split(' ')[0]}
      </strong>
      <Dropdown
        trigger={['click']}
        placement="bottomRight"
        menu={{
          items: [
            { key: 'info', type: 'group', label: (
              <div className={styles.identity}>
                <strong style={{ color: token.colorText }}>{user.name}</strong>
                Роль: {user.role}
              </div>
            ) },
            { type: 'divider' },
            {
              key: 'profile', icon: <UserOutlined />, label: 'Мой профиль',
              onClick: () => {
                if (from !== '/profile') void navigate('/profile', { state: { from } })
              },
            },
            { type: 'divider' },
            { key: 'logout', icon: <LogoutOutlined />, label: 'Выйти', onClick: () => void logout() },
          ],
        }}
      >
        <Button aria-label="Меню пользователя" icon={<MoreOutlined />} />
      </Dropdown>
    </>
  )
}
