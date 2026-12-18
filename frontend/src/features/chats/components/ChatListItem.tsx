import { personalChatActions } from '../model/useChatList'
import { DeleteOutlined, EditOutlined, MoreOutlined } from '@ant-design/icons'
import { Button, Dropdown, Spin } from 'antd'
import { Link } from 'react-router'
import type { Chat, Hit } from '../api/chatsApi'
import { formatChatDate } from '../lib/formatChatDate'
import { useChatGeneration } from '../model/ChatGenerationProvider'
import { running } from '../model/generationStore'
import { chatPath } from '../model/chatKeys'
import styles from './ChatSidebar.module.css'

export function ChatListItem({ item, active, rename, remove }: {
  item: Chat | Hit
  active: boolean
  rename: () => void
  remove: () => void
}) {
  const job = useChatGeneration().job(item.chat_id)
  const actions = {
    rename: { key: 'rename', label: 'Переименовать', icon: <EditOutlined />, onClick: rename },
    remove: { key: 'remove', label: 'Удалить', danger: true, icon: <DeleteOutlined />, onClick: remove },
  }
  const items = personalChatActions(item).map(key => actions[key])
  return <li className={active ? styles.active : undefined}>
    <Link to={chatPath(item.chat_id)} aria-current={active ? 'page' : undefined}>
      <strong title={item.title}>{item.title}</strong>
      <small>{'updated_at' in item ? formatChatDate(item.updated_at)
        : item.message_id ? item.snippet : 'Совпало название'}</small>
    </Link>
    {running(job) && <Spin size="small" aria-label="Активный запрос" />}
    {items.length > 0 &&
      <Dropdown trigger={['click']} menu={{ items }}>
        <Button type="text" size="small" aria-label={'Действия чата ' + item.title} icon={<MoreOutlined />} />
      </Dropdown>}
  </li>
}
