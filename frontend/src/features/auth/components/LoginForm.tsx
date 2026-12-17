import { theme, Alert, Button, Form, Input, Typography } from 'antd'
import { useAuth } from '../model/AuthProvider'
import { useSubmission } from '../model/useSubmission'
import type { Login } from '../api/authApi'
import styles from './auth.module.css'

export function LoginForm() {
  const { token } = theme.useToken()
  const { login } = useAuth()
  const { loading, error, onFinish } = useSubmission(login)
  return (
    <Form<Login> clearOnDestroy layout="vertical" requiredMark={false} onFinish={onFinish} disabled={loading}>
      <h1>Вход в ИИ Шлюз</h1>
      <p style={{ color: token.colorTextSecondary }}><Typography.Text type="secondary">Войдите с логином и паролем, выданными администратором.</Typography.Text></p>
      {error && <Alert type="error" title={error} role="alert" />}
      <Form.Item label="Логин" name="login" rules={[
        { required: true, message: 'Укажите логин' },
        { max: 256, message: 'Максимум 256 символов' },
      ]}>
        <Input size="large" placeholder="Введите логин" autoComplete="username" />
      </Form.Item>
      <Form.Item label="Пароль" name="password" rules={[{ required: true, message: 'Введите пароль' }]}>
        <Input.Password size="large" placeholder="Введите пароль" autoComplete="current-password" />
      </Form.Item>
      <Button block type="primary" size="large" htmlType="submit" loading={loading}>Войти</Button>
      <div className={styles.footer} style={{ color: token.colorTextSecondary }}><Typography.Text type="secondary">
        Не получается войти? Обратитесь к администратору.
      </Typography.Text></div>
    </Form>
  )
}
