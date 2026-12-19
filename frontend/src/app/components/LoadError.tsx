import { Button } from 'antd'
import { DataState } from '../../shared/ui/DataState'

export function LoadError({ title, description, denied, retry, busy, compact, back }: {
  title: string, description?: string, denied?: boolean, retry?: () => void,
  busy?: boolean, compact?: boolean, back?: () => void
}) {
  return <DataState kind={denied ? 'denied' : 'error'} title={title} inline compact={compact}
    description={description ?? (denied ? 'Объект удалён или у вас нет доступа.' : undefined)}
    retry={retry} busy={busy}>
    {back && <Button type="text" onClick={back}>К моим чатам</Button>}
  </DataState>
}
