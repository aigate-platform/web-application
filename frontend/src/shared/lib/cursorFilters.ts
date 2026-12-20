export interface CursorFilterState<Filters> {
  filters: Partial<Filters>
  cursors: string[]
}

type CursorFilterAction<Filters> = { type: 'filter'; change: Partial<Filters> } | { type: 'reset' } |
  { type: 'next'; cursor: string } | { type: 'back' }

export function cursorFilters<Filters>(state: CursorFilterState<Filters>,
  action: CursorFilterAction<Filters>): CursorFilterState<Filters> {
  switch (action.type) {
    case 'filter':
      return { filters: { ...state.filters, ...action.change }, cursors: [] }
    case 'reset':
      return { filters: {}, cursors: [] }
    case 'next':
      return state.cursors.includes(action.cursor) ? state : { ...state, cursors: [...state.cursors, action.cursor] }
    case 'back':
      return { ...state, cursors: state.cursors.slice(0, -1) }
  }
}
