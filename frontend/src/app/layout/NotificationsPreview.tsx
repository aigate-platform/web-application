import { BellOutlined } from '@ant-design/icons'
import { Button, Popover, Typography } from 'antd'
import { useState } from 'react'

export function NotificationsPreview() {
  const [open, setOpen] = useState(false)
  return <Popover open={open} onOpenChange={setOpen} trigger="click" placement="bottomRight"
    title="Уведомления" content={<Typography.Text type="secondary">Уведомления пока недоступны</Typography.Text>}>
    <Button icon={<BellOutlined />} aria-label="Уведомления" aria-expanded={open}
      onKeyDown={event => { if (event.key === 'Escape') setOpen(false) }} />
  </Popover>
}
