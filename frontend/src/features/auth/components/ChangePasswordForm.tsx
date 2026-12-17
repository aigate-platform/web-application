import { theme, Alert, Button, Form, Input, Typography } from 'antd'
import { LockOutlined } from '@ant-design/icons'
import { useAuth } from '../model/AuthProvider'
import { useSubmission } from '../model/useSubmission'
import type { PasswordChange } from '../api/authApi'

type Values = PasswordChange & { confirmPassword: string }

export function ChangePasswordForm({ required = false }: { required?: boolean }) {
  const { token } = theme.useToken()
  const { changePassword, logout } = useAuth()
  const { loading, error, onFinish } = useSubmission<Values>(({ current_password, new_password }) =>
    changePassword({ current_password, new_password }))
  return (
    <Form<Values> clearOnDestroy layout="vertical" requiredMark={false} onFinish={onFinish} disabled={loading}>
      <h1>Задайте новый пароль</h1>
      {required && <>
        <p style={{ color: token.colorTextSecondary }}><Typography.Text type="secondary">При первом входе текущий пароль — временный.</Typography.Text></p>
        <Alert type="warning" showIcon icon={<LockOutlined />} title="До смены пароля кабинет недоступен." />
      </>}
      {error && <Alert type="error" title={error} role="alert" />}
      <Form.Item name="current_password" label="Текущий пароль"
        rules={[{ required: true, message: 'Введите текущий пароль' }]}>
        <Input.Password size="large" autoComplete="current-password" placeholder="Введите текущий пароль" />
      </Form.Item>
      <Form.Item name="new_password" label="Новый пароль" extra="Минимум 12 символов."
        rules={[{ required: true, message: 'Введите новый пароль' },
          { validator: (_, value?: string) => !value || [...value].length >= 12
            ? Promise.resolve() : Promise.reject(new Error('Пароль слишком короткий')) }]}>
        <Input.Password size="large" autoComplete="new-password" placeholder="Введите новый пароль" />
      </Form.Item>
      <Form.Item name="confirmPassword" label="Повторите новый пароль" dependencies={['new_password']}
        rules={[{ required: true, message: 'Повторите новый пароль' },
          ({ getFieldValue }) => ({ validator: (_, value) => !value || value === getFieldValue('new_password')
            ? Promise.resolve() : Promise.reject(new Error('Пароли не совпадают')) })]}>
        <Input.Password size="large" autoComplete="new-password" placeholder="Введите новый пароль ещё раз" />
      </Form.Item>
      <Button block type="primary" size="large" htmlType="submit" loading={loading}>Сохранить пароль</Button>
      {required && <Button block type="link" onClick={logout}>Выйти</Button>}
    </Form>
  )
}
