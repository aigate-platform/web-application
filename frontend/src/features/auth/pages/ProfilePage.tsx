import { useState } from 'react'
import { ArrowLeftOutlined, LockOutlined } from '@ant-design/icons'
import { App, Avatar, Button, Card, Descriptions, Flex, Modal, Tag, Typography, theme } from 'antd'
import { Link, useLocation } from 'react-router'
import { profileReturnPath } from '../../../app/router/navigation'
import { ChangePasswordForm } from '../components/ChangePasswordForm'
import { initials, roleLabels, statusLabels } from '../model/account'
import { useAuth } from '../model/AuthProvider'

export function ProfilePage() {
  const { state } = useAuth()
  const location = useLocation()
  const { token } = theme.useToken()
  const { message } = App.useApp()
  const [open, setOpen] = useState(false)
  const [saving, setSaving] = useState(false)
  if (state.status !== 'authenticated') return null
  const { account } = state.info
  const role = roleLabels[account.role]
  const back = profileReturnPath(account.role, location.state?.from)

  return (
    <Flex vertical gap={16}>
      <Link to={back} replace style={{ color: token.colorPrimary, alignSelf: 'flex-start' }}>
        <ArrowLeftOutlined /> Вернуться в кабинет
      </Link>
      <Card title="Учётная запись">
        <Flex vertical gap={24}>
          <Flex gap={16} align="center">
            <Avatar size={56} style={{ background: token.colorPrimary, flexShrink: 0 }}>
              {initials(account.display_name)}
            </Avatar>
            <Flex vertical align="start" gap={4} style={{ minWidth: 0 }}>
              <Typography.Title level={4} style={{ margin: 0, overflowWrap: 'anywhere' }}>
                {account.display_name}
              </Typography.Title>
              {account.is_primary_admin && <Tag color={token.colorPrimary}>Главный администратор</Tag>}
            </Flex>
          </Flex>
          <Descriptions column={{ xs: 1, sm: 1, md: 1, lg: 2, xl: 2, xxl: 2 }} size="small" colon={false}
            styles={{ label: { width: '42%' }, content: { overflowWrap: 'anywhere' } }}
            items={[
              { key: 'login', label: 'Логин', children: account.login },
              { key: 'role', label: 'Системная роль', children: role.charAt(0).toUpperCase() + role.slice(1) },
              { key: 'created', label: 'Дата создания', children: new Date(account.created_at).toLocaleDateString('ru-RU') },
              { key: 'status', label: 'Статус', children: statusLabels[account.status] },
            ]}
          />
        </Flex>
      </Card>
      <Card title="Безопасность">
        <Flex align="center" justify="space-between" gap={16} wrap>
          <Flex align="center" gap={8}>
            <LockOutlined style={{ color: token.colorPrimary }} />
            <Typography.Text strong>Пароль</Typography.Text>
          </Flex>
          <Button type="primary" onClick={() => setOpen(true)}>Сменить пароль</Button>
        </Flex>
      </Card>
      <Modal title="Сменить пароль" open={open} footer={null} destroyOnHidden
        onCancel={() => { if (!saving) setOpen(false) }} closable={!saving}>
        <ChangePasswordForm
          onCancel={() => setOpen(false)}
          onSaving={setSaving}
          onSuccess={() => {
            setOpen(false)
            void message.success('Пароль успешно изменён')
          }}
        />
      </Modal>
    </Flex>
  )
}
