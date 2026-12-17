import { DeleteOutlined, EditOutlined, MoreOutlined } from '@ant-design/icons'
import { Button, Dropdown, Tooltip } from 'antd'
import { Link } from 'react-router'
import type { Chat, Hit } from '../api/chatsApi'
import { formatChatDate } from '../lib/formatChatDate'
import { chatPath } from '../model/chatKeys'
import styles from './ChatSidebar.module.css'

export function ChatListItem({ item, active, rename, remove }: {
  item: Chat | Hit
  active: boolean
  rename: () => void
  remove: () => void
}) {
  return <li className={active ? styles.active : undefined}>
    <Link to={chatPath(item.chat_id)} aria-current={active ? 'page' : undefined}>
      <Tooltip title={item.title} placement="topLeft"><strong>{item.title}</strong></Tooltip>
      <small>{'updated_at' in item ? formatChatDate(item.updated_at)
        : item.message_id ? item.snippet : 'Совпало название'}</small>
    </Link>
    {(!('can_write' in item) || item.can_write) &&
      <Dropdown trigger={['click']} menu={{ items: [
        { key: 'rename', label: 'Переименовать', icon: <EditOutlined />, onClick: rename },
        { key: 'remove', label: 'Удалить', danger: true, icon: <DeleteOutlined />, onClick: remove },
      ] }}>
        <Button type="text" size="small" aria-label={'Действия чата ' + item.title} icon={<MoreOutlined />} />
      </Dropdown>}
  </li>
}
