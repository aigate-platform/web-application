import { CheckCircleOutlined } from '@ant-design/icons'
import { App as AntApp, Button, Typography } from 'antd'

export function App() {
  const { message } = AntApp.useApp()

  return (
    <main>
      <Typography.Title level={1}>AI-шлюз</Typography.Title>
      <Typography.Paragraph>Технический экран проверки интерфейса</Typography.Paragraph>
      <Button
        icon={<CheckCircleOutlined />}
        onClick={() => message.success('Уведомления работают')}
      >
        Проверить уведомление
      </Button>
    </main>
  )
}
