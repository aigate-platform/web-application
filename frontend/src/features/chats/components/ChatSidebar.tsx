import { LoadError } from '../../../app/components/LoadError'
import { accessLost } from '../lib/messageHistory'
import { useEffect, useState } from 'react'
import { LeftOutlined, PlusOutlined, RightOutlined, SearchOutlined } from '@ant-design/icons'
import { Alert, App, Button, Input, Modal, Skeleton } from 'antd'
import { useNavigate } from 'react-router'
import type { Chat, Hit } from '../api/chatsApi'
import { chatPath, validTitle } from '../model/chatKeys'
import { useChatGeneration } from '../model/ChatGenerationProvider'
import { useChatList } from '../model/useChatList'
import { useChatMutations } from '../model/useChatMutations'
import { ChatListItem } from './ChatListItem'
import scrollStyles from './ChatScrollbar.module.css'
import styles from './ChatSidebar.module.css'

export function ChatSidebar({ user, id, onCreated }: {
  user: string, id?: string, onCreated: (id: string) => void
}) {
  const [collapsed, setCollapsed] = useState(false)
  const toggleLabel = collapsed ? 'Развернуть панель чатов' : 'Свернуть панель чатов'
  const navigate = useNavigate()
  const { message } = App.useApp()
  const [input, setInput] = useState('')
  const [q, setQ] = useState('')
  const [editing, setEditing] = useState<Chat | Hit>()
  const [deleting, setDeleting] = useState<Chat | Hit>()
  const [title, setTitle] = useState('')
  const store = useChatGeneration()
  const list = useChatList(user, q)
  useEffect(() => {
    for (const row of list.rows) {
      if ('active_request_id' in row) store.resume(row.chat_id, row.active_request_id)
    }
  }, [store, list.rows])
  const { create, rename, remove } = useChatMutations(user)
  useEffect(() => {
    const timer = setTimeout(() => setQ(input.trim()), input.trim() ? 350 : 0)
    return () => clearTimeout(timer)
  }, [input])

  function newChat() {
    create.mutate(undefined, {
      onSuccess: chat => {
        setInput('')
        setQ('')
        onCreated(chat.chat_id)
        navigate(chatPath(chat.chat_id))
      },
      onError: () => message.error('Не удалось создать чат'),
    })
  }
  function save() {
    if (!editing || !validTitle(title) || rename.isPending) return
    rename.mutate({ id: editing.chat_id, title: title.trim() }, {
      onSuccess: () => setEditing(undefined),
    })
  }
  function confirmDelete() {
    if (!deleting || remove.isPending) return
    remove.mutate(deleting.chat_id, {
      onSuccess: (_, removed) => {
        store.stop(removed)
        setDeleting(undefined)
        if (id === removed) navigate('/chats', { replace: true })
      },
    })
  }
  const denied = accessLost(list.error)
  const failure = <LoadError compact denied={denied} busy={list.isFetching}
          title={denied ? 'Чаты недоступны' : 'Не удалось загрузить чаты'}
          description={denied ? 'Нет доступа к списку чатов.' : undefined}
          retry={() => list.isFetchNextPageError ? list.fetchNextPage() : list.refetch()} />
  const loading = list.isPending || input.trim() !== q
  return <aside className={styles.panel} data-collapsed={collapsed} aria-label="Мои чаты">
    <div className={styles.heading}>
      {!collapsed && <h2>Мои чаты</h2>}
      <Button type="text" title={toggleLabel} aria-label={toggleLabel} aria-expanded={!collapsed}
        icon={collapsed ? <RightOutlined /> : <LeftOutlined />} onClick={() => setCollapsed(!collapsed)} />
    </div>
    <Button type="primary" icon={<PlusOutlined />} loading={create.isPending} onClick={newChat}>Новый чат</Button>
    <Input prefix={<SearchOutlined />} allowClear placeholder="Поиск чатов" aria-label="Поиск чатов"
      value={input} onChange={event => setInput(event.target.value)} />
    <div className={styles.label}>{input.trim() ? 'Результаты поиска' : 'Недавние'}</div>
    <div className={styles.scroll + ' ' + scrollStyles.scrollbar} key={q}>
      {loading ? <Skeleton active /> : <>
        {list.isError && !list.isFetchNextPageError && failure}
        <ul>{!denied && list.rows.map(item => <ChatListItem
          key={JSON.stringify([item.chat_id, 'message_id' in item && item.message_id])}
          item={item} active={item.chat_id === id}
          rename={() => { rename.reset(); setEditing(item); setTitle(item.title) }}
          remove={() => { remove.reset(); setDeleting(item) }} />)}</ul>
        {list.isError ? list.isFetchNextPageError && failure
          : list.hasNextPage ? <Button block loading={list.isFetchingNextPage} disabled={list.isFetching}
            onClick={() => list.fetchNextPage()}>Показать ещё</Button>
          : !list.rows.length && <p>{q ? 'Чаты не найдены' : 'У вас пока нет чатов'}</p>}
      </>}
    </div>
    <Modal open={!!editing} title="Переименовать чат" okText="Сохранить" cancelText="Отмена"
      onCancel={() => !rename.isPending && setEditing(undefined)} onOk={save}
      okButtonProps={{ disabled: !validTitle(title) }} confirmLoading={rename.isPending}>
      <Input value={title} aria-label="Название чата" onChange={event => setTitle(event.target.value)}
        onPressEnter={save} disabled={rename.isPending} />
      {!validTitle(title) && <p>Введите название от 1 до 256 символов</p>}
      {rename.isError && <Alert type="error" title="Не удалось переименовать чат" />}
    </Modal>
    <Modal open={!!deleting} title="Удалить чат?" okText="Удалить" cancelText="Отмена"
      onCancel={() => !remove.isPending && setDeleting(undefined)} onOk={confirmDelete}
      okButtonProps={{ danger: true }} confirmLoading={remove.isPending}>
      <p style={{ overflowWrap: 'anywhere' }}>Чат «{deleting?.title}» и его история станут недоступны.</p>
      {remove.isError && <Alert type="error" title="Не удалось удалить чат" />}
    </Modal>
  </aside>
}
