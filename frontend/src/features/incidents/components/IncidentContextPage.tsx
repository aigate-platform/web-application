import { useQuery } from '@tanstack/react-query'
import { incidentsPath } from '../../../app/router/navigation'
import { ServiceContextPage } from '../../chats/components/ServiceContextPage'
import { getIncident, getIncidentContext } from '../api/incidentsApi'

export function IncidentContextPage({ user, id }: { user: string, id: string }) {
  const detail = useQuery({ queryKey: ['incident', user, id], queryFn: ({ signal }) => getIncident(id, signal), gcTime: 0 })
  return <ServiceContextPage queryScope={['incidentContext', user, id]}
    back={{ to: incidentsPath + '/' + encodeURIComponent(id), label: 'К инциденту' }}
    list={(cursor, signal) => getIncidentContext(id, cursor, signal)}
    enabled={detail.isSuccess && detail.data.context_available}
    unavailable={detail.data?.context_available === false}
    failure={detail.isError ? { error: detail.error, busy: detail.isFetching,
      retry: () => { void detail.refetch() } } : undefined} />
}
