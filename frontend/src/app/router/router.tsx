import { FileLibrary } from '../../features/files/components/FileLibrary'
import { KnowledgeLibrary } from '../../features/knowledge/components/KnowledgeLibrary'
import { SkillsPage } from '../../features/skills/components/SkillsPage'
import { AdminSettingsPage } from '../../features/adminSettings/components/AdminSettingsPage'
import { DlpRulesPage } from '../../features/dlpRules/components/DlpRulesPage'
import { useQueryClient } from '@tanstack/react-query'
import { historyKey } from '../../features/chats/model/chatKeys'
import type { Session } from '../../features/auth/api/authApi'
import { ChatGenerationProvider } from '../../features/chats/model/ChatGenerationProvider'
import { ChatSidebar } from '../../features/chats/components/ChatSidebar'
import { PersonalChatsPage } from '../../features/chats/pages/PersonalChatsPage'
import { useChat } from '../../features/chats/model/useChat'
import { Button, Result, Spin } from 'antd'
import { createBrowserRouter, Navigate, Outlet, useLocation, useParams } from 'react-router'
import { AuthLayout } from '../../features/auth/components/AuthLayout'
import { ChangePasswordPage } from '../../features/auth/pages/ChangePasswordPage'
import { LoginPage } from '../../features/auth/pages/LoginPage'
import { useAuth } from '../../features/auth/model/AuthProvider'
import { AppLayout } from '../layout/AppLayout'
import { NotificationsPreview } from '../layout/NotificationsPreview'
import { ProfilePage } from '../../features/auth/pages/ProfilePage'
import { activeCabinet, isChatPath, cabinets, profileReturnPath, sections } from './navigation'
import { NotFoundPage } from './NotFoundPage'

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
  const target = destinations.includes(path) || isChatPath(path) ? path : location.state?.from
  if (state.status === 'anonymous') {
    return path === '/login' ? <Outlet /> : <Navigate replace to="/login" state={{ from: state.signedOut ? undefined : target }} />
  }
  if (state.status === 'required') {
    return path === '/change-password' ? <Outlet /> :
      <Navigate replace to="/change-password" state={{ from: target }} />
  }
  if (state.status !== 'authenticated') return denied
  if (!path || path === '/login' || path === '/change-password') {
    const next = isChatPath(target) ? target : destinations.find(destination => destination === target)
    return <Navigate replace to={next ?? '/chats'} />
  }
  return <Outlet />
}

function FilesPage() {
  const { state } = useAuth()
  return state.status === 'authenticated' ?
    <FileLibrary user={state.info.account.user_id} knowledge={KnowledgeLibrary} /> : denied
}

function AdminKnowledgePage() {
  const { state } = useAuth()
  return state.status === 'authenticated' && state.info.account.role === 'administrator' ?
    <KnowledgeLibrary user={state.info.account.user_id} admin /> : denied
}

function AdminSettingsRoute() {
  const { state } = useAuth()
  return state.status === 'authenticated' && state.info.account.role === 'administrator'
    ? <AdminSettingsPage user={state.info.account.user_id} /> : denied
}

function AdminDlpRulesRoute() {
  const { state } = useAuth()
  return state.status === 'authenticated' && state.info.account.role === 'administrator'
    ? <DlpRulesPage user={state.info.account.user_id} /> : denied
}

function PersonalSkillsPage() {
  const { state } = useAuth()
  return state.status === 'authenticated' ? <SkillsPage user={state.info.account.user_id} /> : denied
}

function Cabinet() {
  const { state } = useAuth()
  const location = useLocation()
  const path = location.pathname.replace(/\/+$/, '')
  if (state.status !== 'authenticated') return denied
  const { account } = state.info
  return <ChatGenerationProvider key={account.user_id} user={account.user_id}>
    <Workspace account={account} path={path} from={location.state?.from} />
  </ChatGenerationProvider>
}

function Workspace({ account, path, from }: {
  account: Session['account'], path: string, from: unknown
}) {
  const { chatId } = useParams()
  const client = useQueryClient()
  const chats = path === '/chats' || isChatPath(path)
  const chat = useChat(account.user_id, chatId)
  const chatTitle = chat.isSuccess ? chat.data.title : chatId ? 'Мои чаты' : 'Новый чат'
  const profile = path === '/profile'
  const cabinet = activeCabinet(account.role, profile ? profileReturnPath(account.role, from) : path)
  if (!cabinet) return denied
  return <AppLayout
    cabinet={cabinet}
    cabinets={cabinets[account.role]}
    user={account}
    sectionPanel={chats && <ChatSidebar user={account.user_id} id={chatId} onCreated={id => client.removeQueries({ queryKey: historyKey(account.user_id, id) })} />}
    pageTitle={chats ? chatTitle : profile ? 'Мой профиль' : undefined}
    responsiveMenu={path === '/admin/settings' || path === '/admin/dlp/rules'}
    headerExtra={import.meta.env.DEV && import.meta.env.MODE === 'mock' && <small>Локальный мок</small>}
    notifications={<NotificationsPreview />}
  >
    {chats ? <PersonalChatsPage chat={chat} currentUserId={account.user_id} /> : undefined}
  </AppLayout>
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
        { path: '/chats/:chatId?', caseSensitive: true, element: null },
        { path: '/files', caseSensitive: true, element: <FilesPage /> },
        { path: '/skills', caseSensitive: true, element: <PersonalSkillsPage /> },
        { path: '/admin/knowledge', caseSensitive: true, element: <AdminKnowledgePage /> },
        { path: '/admin/settings', caseSensitive: true, element: <AdminSettingsRoute /> },
        { path: '/admin/dlp/rules', caseSensitive: true, element: <AdminDlpRulesRoute /> },
        ...sections.filter(section => !['/chats', '/files', '/skills', '/admin/knowledge', '/admin/settings', '/admin/dlp/rules'].includes(section.path)).map(({ path, title }) => ({
          path, caseSensitive: true, element: <section aria-label={title}>Раздел в разработке</section>,
        })),
      ] },
    ],
  },
  { path: '/403', element: denied },
  { path: '*', element: <NotFoundPage /> },
])
