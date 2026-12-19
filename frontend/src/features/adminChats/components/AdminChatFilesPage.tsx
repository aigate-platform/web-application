import { adminChatsPath } from '../../../app/router/navigation'
import { ServiceFilesPage } from '../../files/components/ServiceFilesPage'
import { downloadAdminFile, getAdminChatFiles, previewAdminFile } from '../api/adminChatsApi'

export function AdminChatFilesPage({ user, id }: { user: string, id: string }) {
  return <ServiceFilesPage user={user} queryScope={['adminChatFiles', user, id]} title="Связанные файлы"
    paginationLabel="Страницы связанных файлов" emptyTitle="У чата нет связанных файлов"
    back={{ to: adminChatsPath + '/' + encodeURIComponent(id), label: 'К чату' }}
    list={(cursor, signal) => getAdminChatFiles(id, cursor, signal)} download={downloadAdminFile} preview={previewAdminFile} />
}
