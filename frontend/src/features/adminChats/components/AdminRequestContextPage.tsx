import { ApiError } from '../../../api/errors'
import { adminChatsPath } from '../../../app/router/navigation'
import { ServiceContextPage } from '../../chats/components/ServiceContextPage'
import { getAdminRequestContext } from '../api/adminChatsApi'

export function AdminRequestContextPage({ user, chatId, requestId }: { user: string, chatId: string, requestId: string }) {
  return <ServiceContextPage queryScope={['adminRequestContext', user, requestId]}
    back={{ to: adminChatsPath + '/' + encodeURIComponent(chatId), label: 'К чату' }}
    list={async (cursor, signal) => {
      const page = await getAdminRequestContext(requestId, cursor, signal)
      if (page.items.some(item => item.request_id !== requestId)) throw new ApiError('invalid-response')
      return page
    }} />
}
