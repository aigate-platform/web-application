import { CheckOutlined, DownOutlined } from '@ant-design/icons'
import { Button, Dropdown } from 'antd'
import type { Catalog, Choice } from '../api/chatsApi'
import { modelName } from '../lib/generation'
import styles from './MessageComposer.module.css'

export function ModelSelector({ catalog, choice, disabled, select, refresh }: {
  catalog?: Catalog
  choice?: Choice
  disabled: boolean
  select: (model: Choice) => void
  refresh: () => void
}) {
  const title = !choice ? 'Выбрать модель' : choice.mode === 'auto' ? 'Auto' : modelName(catalog, choice.model_id)
  const key = choice?.mode === 'auto' ? 'auto' : choice ? 'manual:' + choice.model_id : ''
  return <Dropdown trigger={['click']} placement="topLeft" disabled={disabled}
    onOpenChange={open => { if (open) refresh() }}
    menu={{ selectable: true, selectedKeys: [key], items: [
      { key: 'auto', label: 'Автоматический выбор', disabled: !catalog?.auto_available,
        icon: key === 'auto' && <CheckOutlined />, onClick: () => select({ mode: 'auto' }) },
      { type: 'divider' },
      ...(catalog?.items ?? []).map(item => ({
        key: 'manual:' + item.model_id, disabled: !item.available,
        icon: key === 'manual:' + item.model_id && <CheckOutlined />,
        label: <div className={styles.option}>{item.display_name}
          <small>{item.deployment_type === 'local' ? 'Локальная' : 'Внешняя'}{!item.available && ' · Недоступна'}</small>
        </div>,
        onClick: () => select({ mode: 'manual', model_id: item.model_id }),
      })),
    ] }}>
    <Button className={styles.model} disabled={disabled} type="text" title="Выбрать модель" aria-label={'Модель: ' + title}>
      <span className={styles.modelName}>{title}</span> <DownOutlined />
    </Button>
  </Dropdown>
}
