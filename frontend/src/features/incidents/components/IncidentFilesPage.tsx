import { incidentsPath } from '../../../app/router/navigation'
import { ServiceFilesPage } from '../../files/components/ServiceFilesPage'
import { downloadIncidentFile, getIncidentFiles, previewIncidentFile } from '../api/incidentsApi'

export function IncidentFilesPage({ user, id }: { user: string, id: string }) {
  return <ServiceFilesPage user={user} queryScope={['incidentFilePages', user, id]} title="Файлы инцидента"
    paginationLabel="Страницы файлов инцидента" emptyTitle="У инцидента нет связанных файлов"
    back={{ to: incidentsPath + '/' + encodeURIComponent(id), label: 'К инциденту' }}
    list={(cursor, signal) => getIncidentFiles(id, { cursor, limit: 10, signal })}
    download={(fileId, signal) => downloadIncidentFile(id, fileId, signal)}
    preview={(fileId, signal) => previewIncidentFile(id, fileId, signal)} />
}
