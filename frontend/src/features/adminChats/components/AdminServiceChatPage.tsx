import { PaperClipOutlined, RightOutlined } from '@ant-design/icons'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ApiError } from '../../../api/errors'
import detail from '../../../app/components/WorkspaceDetail.module.css'
import { adminChatsPath } from '../../../app/router/navigation'
import { ServiceChatView } from '../../chats/components/ServiceChatView'
import { useServiceChatHistory } from '../../chats/model/useServiceChatHistory'
import { getAdminChat, getAdminMessages } from '../api/adminChatsApi'
import { useAdminChatOwner } from '../model/useAdminChatOwner'

export function AdminServiceChatPage({ user, id }: { user: string, id: string }) {
  const chat = useQuery({
    queryKey: ['adminChat', user, id],
    queryFn: async ({ signal }) => {
      const data = await getAdminChat(id, signal)
      if (data.chat_id !== id) throw new ApiError('invalid-response')
      return data
    },
    gcTime: 0,
  })
  const { history, messages, loadOlder, retryHistory } = useServiceChatHistory(
    ['adminChatMessages', user, id], chat.isSuccess ? id : undefined,
    (cursor, signal) => getAdminMessages(id, cursor, signal),
  )
  const ownerName = useAdminChatOwner(user, chat.isSuccess ? chat.data.owner_id : undefined)
  const failed = chat.isError ? chat : history.isError ? history : undefined
  return <ServiceChatView administrative user={user} chat={chat.data} ownerName={ownerName} messages={messages}
    requestAction={requestId => <Link className={detail.link}
      to={adminChatsPath + '/' + encodeURIComponent(id) + '/requests/' + encodeURIComponent(requestId) + '/context'}>
      Обработанный контекст
    </Link>}
    related={<Link to={adminChatsPath + '/' + encodeURIComponent(id) + '/files'}>
      <PaperClipOutlined aria-hidden="true" />
      <span>Связанные файлы</span>
      <RightOutlined aria-hidden="true" />
    </Link>}
    back={{ to: adminChatsPath, label: 'К журналу чатов' }} pending={history.isPending}
    failure={failed && { error: failed.error, busy: failed.isFetching,
      retry: failed === history ? retryHistory : () => { void failed.refetch() } }}
    loadOlder={history.hasNextPage ? loadOlder : undefined} fetchingOlder={history.isFetchingNextPage} />
}
