import { cursorFilters, type CursorFilterState } from '../../../shared/lib/cursorFilters'
import type { IncidentFilters } from '../api/incidentsApi'

export const initialIncidentJournal: CursorFilterState<IncidentFilters> = { filters: {}, cursors: [] }
export const incidentJournal = cursorFilters<IncidentFilters>
