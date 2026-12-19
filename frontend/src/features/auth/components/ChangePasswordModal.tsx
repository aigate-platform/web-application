import { useState } from 'react'
import { App, Modal } from 'antd'
import { ChangePasswordForm } from './ChangePasswordForm'

export function ChangePasswordModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { message } = App.useApp()
  const [saving, setSaving] = useState(false)

  return (
    <Modal title="Сменить пароль" open={open} footer={null} destroyOnHidden
      onCancel={() => { if (!saving) onClose() }} closable={!saving}>
      <ChangePasswordForm
        onCancel={onClose}
        onSaving={setSaving}
        onSuccess={() => {
          onClose()
          void message.success('Пароль успешно изменён')
        }}
      />
    </Modal>
  )
}
