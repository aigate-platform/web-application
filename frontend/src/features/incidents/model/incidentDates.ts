export { formatUtcDateTime as formatIncidentDate } from '../../../shared/lib/formatUtcDateTime'

export function incidentPeriod(from: string | null, to: string | null) {
  return {
    from: from ? from + 'T00:00:00.000Z' : undefined,
    to: to ? to + 'T23:59:59.999Z' : undefined,
  }
}
