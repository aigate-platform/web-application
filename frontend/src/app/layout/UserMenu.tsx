import { Button, Dropdown, theme } from 'antd'
import { LockOutlined, LogoutOutlined, MoreOutlined } from '@ant-design/icons'
import styles from './AppLayout.module.css'

export interface UserInfo {
  name: string
  role: string
}

export function UserMenu({ user }: { user: UserInfo }) {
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
            { key: 'password', icon: <LockOutlined />, label: 'Сменить пароль', disabled: true },
            { type: 'divider' },
            { key: 'logout', icon: <LogoutOutlined />, label: 'Выйти', disabled: true },
          ],
        }}
      >
        <Button aria-label="Меню пользователя" icon={<MoreOutlined />} />
      </Dropdown>
    </>
  )
}
