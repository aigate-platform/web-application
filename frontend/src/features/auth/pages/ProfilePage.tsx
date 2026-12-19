import { useState } from 'react'
import { ArrowLeftOutlined, LockOutlined } from '@ant-design/icons'
import { Avatar, Badge, Button, Card, Descriptions, Divider, Flex, Tag, Typography, theme } from 'antd'
import { Link, useLocation } from 'react-router'
import { profileReturnPath } from '../../../app/router/navigation'
import { ChangePasswordModal } from '../components/ChangePasswordModal'
import { initials, roleLabels, statusLabels } from '../model/account'
import { useAuth } from '../model/AuthProvider'
import styles from './ProfilePage.module.css'

const badgeStatus = {
  active: 'success',
  blocked: 'error',
  deleted: 'default',
} as const satisfies Record<keyof typeof statusLabels, string>

export function ProfilePage() {
  const { state } = useAuth()
  const location = useLocation()
  const { token } = theme.useToken()
  const [open, setOpen] = useState(false)
  if (state.status !== 'authenticated') return null
  const { account } = state.info
  const role = roleLabels[account.role]
  const back = profileReturnPath(account.role, location.state?.from)

  return (
    <Flex vertical gap={16} className={styles.profile}>
      <Link to={back} replace style={{ color: token.colorPrimary, alignSelf: 'flex-start' }}>
        <ArrowLeftOutlined /> Вернуться в кабинет
      </Link>
      <div className={styles.cards}>
        <Card>
          <Flex vertical align="center" gap={12} className={styles.identity}>
            <Avatar size={72} style={{ background: token.colorPrimary }}>
              {initials(account.display_name)}
            </Avatar>
            <Typography.Title level={2} className={styles.name}>
              {account.display_name}
            </Typography.Title>
            <Badge status={badgeStatus[account.status]} text={statusLabels[account.status]} />
            <Divider className={styles.divider} />
            <Flex vertical align="center" gap={4}>
              <Typography.Text type="secondary">Системная роль</Typography.Text>
              <Typography.Text strong>{role.charAt(0).toUpperCase() + role.slice(1)}</Typography.Text>
              {account.is_primary_admin && <Tag color={token.colorPrimary} style={{ marginInlineEnd: 0 }}>Главный администратор</Tag>}
            </Flex>
          </Flex>
        </Card>
        <Flex vertical gap={16}>
          <Card title="Учётная запись">
            <Descriptions column={1} size="small" colon={false}
              styles={{ label: { width: '40%' }, content: { overflowWrap: 'anywhere' } }}
              items={[
                { key: 'login', label: 'Логин', children: account.login },
                { key: 'created', label: 'Дата создания', children: new Date(account.created_at).toLocaleDateString('ru-RU') },
              ]}
            />
          </Card>
          <Card title="Безопасность" className={styles.security}>
            <Flex align="center" justify="space-between" gap={16} wrap>
              <Flex vertical gap={4} className={styles.password}>
                <Typography.Text strong>Пароль</Typography.Text>
                <Typography.Text type="secondary">Для смены пароля потребуется текущий пароль.</Typography.Text>
              </Flex>
              <Button type="primary" icon={<LockOutlined />} onClick={() => setOpen(true)}>Сменить пароль</Button>
            </Flex>
          </Card>
        </Flex>
      </div>
      <ChangePasswordModal open={open} onClose={() => setOpen(false)} />
    </Flex>
  )
}
