import { useLocation } from 'react-router'
import { AppLayout } from '../layout/AppLayout'
import { administration, workspace } from '../router/navigation'

export function Component() {
  const { pathname, search } = useLocation()
  const admin = pathname.startsWith('/admin/')
  const moderator = !admin && new URLSearchParams(search).get('preview') === 'moderator'
  const user = admin
    ? { name: 'Дмитрий Соколов', role: 'администратор' }
    : { name: 'Анна Орлова', role: moderator ? 'модератор' : 'сотрудник' }

  return (
    <AppLayout
      sections={admin ? administration : workspace}
      user={user}
      linkSearch={moderator ? '?preview=moderator' : ''}
      headerExtra={<small>Демо · {user.role}</small>}
    />
  )
}
