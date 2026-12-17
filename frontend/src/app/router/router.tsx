import { Button, Result, Spin } from 'antd'
import { createBrowserRouter, Navigate, Outlet, useLocation } from 'react-router'
import { AuthLayout } from '../../features/auth/components/AuthLayout'
import { ChangePasswordPage } from '../../features/auth/pages/ChangePasswordPage'
import { LoginPage } from '../../features/auth/pages/LoginPage'
import { useAuth } from '../../features/auth/model/AuthProvider'
import { AppLayout } from '../layout/AppLayout'
import { ProfilePage } from '../../features/auth/pages/ProfilePage'
import { roleLabels } from '../../features/auth/model/account'
import { activeCabinet, cabinets, profileReturnPath, sections } from './navigation'

const denied = <Result status="403" title="403" subTitle="Раздел недоступен" />
const destinations = [...sections.map(section => section.path), '/profile']

function SessionGate() {
  const { state, restore, logout } = useAuth()
  const location = useLocation()
  const path = location.pathname.replace(/\/$/, '')
  if (state.status === 'checking') return <Spin fullscreen />
  if (state.status === 'error' || state.status === 'logout-error') {
    const failed = state.status === 'logout-error'
    return <Result status="warning"
      title={failed ? 'Сервер не подтвердил выход' : 'Не удалось проверить сессию'}
      extra={<>
        {failed && <Button onClick={logout}>Повторить выход</Button>}
        <Button onClick={restore}>Проверить сессию</Button>
      </>} />
  }
  const target = destinations.includes(path) ? path : location.state?.from
  if (state.status === 'anonymous') {
    return path === '/login' ? <Outlet /> : <Navigate replace to="/login" state={{ from: state.signedOut ? undefined : target }} />
  }
  if (state.status === 'required') {
    return path === '/change-password' ? <Outlet /> :
      <Navigate replace to="/change-password" state={{ from: target }} />
  }
  if (state.status !== 'authenticated') return denied
  const admin = state.info.account.role === 'administrator'
  if (!path || path === '/login' || path === '/change-password') {
    const next = destinations.find(destination => destination === target)
    return <Navigate replace to={next ?? (admin ? '/admin/usage' : '/chats')} />
  }
  return <Outlet />
}

function Cabinet() {
  const { state } = useAuth()
  const location = useLocation()
  const path = location.pathname.replace(/\/+$/, '')
  if (state.status !== 'authenticated') return denied
  const { account } = state.info
  const profile = path === '/profile'
  const cabinet = activeCabinet(account.role, profile ? profileReturnPath(account.role, location.state?.from) : path)
  if (!cabinet) return denied
  return <AppLayout
    cabinet={cabinet}
    cabinets={cabinets[account.role]}
    user={{ name: account.display_name, role: roleLabels[account.role] }}
    pageTitle={profile ? 'Мой профиль' : undefined}
    headerExtra={import.meta.env.DEV && import.meta.env.MODE === 'mock' && <small>Локальный мок</small>}
  />
}

export const router = createBrowserRouter([
  {
    element: <SessionGate />,
    children: [
      { path: '/', element: null },
      { element: <AuthLayout />, children: [
        { path: '/login', caseSensitive: true, element: <LoginPage /> },
        { path: '/change-password', caseSensitive: true, element: <ChangePasswordPage /> },
      ] },
      { element: <Cabinet />, children: [
        { path: '/profile', caseSensitive: true, element: <ProfilePage /> },
        ...sections.map(({ path, title }) => ({
          path, caseSensitive: true, element: <section aria-label={title}>Раздел в разработке</section>,
        })),
      ] },
    ],
  },
  { path: '/403', element: denied },
  { path: '*', element: <Result status="404" title="404" subTitle="Страница не найдена" /> },
])
