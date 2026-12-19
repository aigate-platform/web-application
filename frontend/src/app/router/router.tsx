import { FileLibrary } from '../../features/files/components/FileLibrary'
import { KnowledgeLibrary } from '../../features/knowledge/components/KnowledgeLibrary'
import { SkillsPage } from '../../features/skills/components/SkillsPage'
import { AdminSettingsPage } from '../../features/adminSettings/components/AdminSettingsPage'
import { DlpRulesPage } from '../../features/dlpRules/components/DlpRulesPage'
import { IncidentsPage } from '../../features/incidents/components/IncidentsPage'
import { IncidentDetailPage } from '../../features/incidents/components/IncidentDetailPage'
import { IncidentChatPage } from '../../features/incidents/components/IncidentChatPage'
import { IncidentContextPage } from '../../features/incidents/components/IncidentContextPage'
import { IncidentFilesPage } from '../../features/incidents/components/IncidentFilesPage'
import { AdminChatJournal } from '../../features/adminChats/components/AdminChatJournal'
import { AdminServiceChatPage } from '../../features/adminChats/components/AdminServiceChatPage'
import { AdminChatFilesPage } from '../../features/adminChats/components/AdminChatFilesPage'
import { AdminRequestContextPage } from '../../features/adminChats/components/AdminRequestContextPage'
import { useQueryClient } from '@tanstack/react-query'
import { historyKey } from '../../features/chats/model/chatKeys'
import type { Session } from '../../features/auth/api/authApi'
import { ChatGenerationProvider } from '../../features/chats/model/ChatGenerationProvider'
import { ChatSidebar } from '../../features/chats/components/ChatSidebar'
import { PersonalChatsPage } from '../../features/chats/pages/PersonalChatsPage'
import { useChat } from '../../features/chats/model/useChat'
import { Button, Result, Spin } from 'antd'
import { createBrowserRouter, matchPath, Navigate, Outlet, useLocation, useParams } from 'react-router'
import { AuthLayout } from '../../features/auth/components/AuthLayout'
import { ChangePasswordPage } from '../../features/auth/pages/ChangePasswordPage'
import { LoginPage } from '../../features/auth/pages/LoginPage'
import { useAuth } from '../../features/auth/model/AuthProvider'
import { AppLayout } from '../layout/AppLayout'
import { NotificationsPreview } from '../layout/NotificationsPreview'
import { ProfilePage } from '../../features/auth/pages/ProfilePage'
import { activeCabinet, adminChatsPath, incidentsPath, isAdminChatPath, isChatPath, isIncidentPath, cabinets, profileReturnPath, sectionPath, sections } from './navigation'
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
  const target = destinations.includes(path) || isChatPath(path) || isIncidentPath(path) || isAdminChatPath(path) ? path : location.state?.from
  if (state.status === 'anonymous') {
    return path === '/login' ? <Outlet /> : <Navigate replace to="/login" state={{ from: state.signedOut ? undefined : target }} />
  }
  if (state.status === 'required') {
    return path === '/change-password' ? <Outlet /> :
      <Navigate replace to="/change-password" state={{ from: target }} />
  }
  if (state.status !== 'authenticated') return denied
  if (!path || path === '/login' || path === '/change-password') {
    const next = isChatPath(target) || isIncidentPath(target) || isAdminChatPath(target) ?
      target : destinations.find(destination => destination === target)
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

function AdminChatJournalRoute() {
  const { state } = useAuth()
  const { pathname } = useLocation()
  return state.status === 'authenticated' && state.info.account.role === 'administrator'
    ? <AdminChatJournal user={state.info.account.user_id} viewing={isAdminChatPath(pathname.replace(/\/+$/, ''))} /> : denied
}

function AdminServiceChatRoute() {
  const { state } = useAuth()
  const { adminChatId } = useParams()
  return state.status === 'authenticated' && state.info.account.role === 'administrator' && adminChatId
    ? <AdminServiceChatPage key={adminChatId} user={state.info.account.user_id} id={adminChatId} /> : denied
}

function AdminChatFilesRoute() {
  const { state } = useAuth()
  const { adminChatId } = useParams()
  return state.status === 'authenticated' && state.info.account.role === 'administrator' && adminChatId
    ? <AdminChatFilesPage key={adminChatId} user={state.info.account.user_id} id={adminChatId} /> : denied
}

function AdminRequestContextRoute() {
  const { state } = useAuth()
  const { adminChatId, requestId } = useParams()
  return state.status === 'authenticated' && state.info.account.role === 'administrator' && adminChatId && requestId
    ? <AdminRequestContextPage key={requestId} user={state.info.account.user_id} chatId={adminChatId} requestId={requestId} /> : denied
}

function IncidentsRoute() {
  const { state } = useAuth()
  const { pathname } = useLocation()
  return state.status === 'authenticated' && activeCabinet(state.info.account.role, incidentsPath)
    ? <IncidentsPage user={state.info.account.user_id} viewing={isIncidentPath(pathname.replace(/\/+$/, ''))} /> : denied
}

function IncidentDetailRoute() {
  const { state } = useAuth()
  const { incidentId } = useParams()
  return state.status === 'authenticated' && incidentId
    ? <IncidentDetailPage user={state.info.account.user_id} id={incidentId} /> : denied
}

function IncidentChatRoute() {
  const { state } = useAuth()
  const { incidentId } = useParams()
  return state.status === 'authenticated' && incidentId
    ? <IncidentChatPage key={incidentId} user={state.info.account.user_id} id={incidentId} /> : denied
}

function IncidentContextRoute() {
  const { state } = useAuth()
  const { incidentId } = useParams()
  return state.status === 'authenticated' && incidentId
    ? <IncidentContextPage key={incidentId} user={state.info.account.user_id} id={incidentId} /> : denied
}

function IncidentFilesRoute() {
  const { state } = useAuth()
  const { incidentId } = useParams()
  return state.status === 'authenticated' && incidentId
    ? <IncidentFilesPage key={incidentId} user={state.info.account.user_id} id={incidentId} /> : denied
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
  const serviceChat = isAdminChatPath(path) || matchPath({ path: incidentsPath + '/:incidentId/chat', caseSensitive: true }, path)
  const context = matchPath({ path: incidentsPath + '/:incidentId/context', caseSensitive: true }, path)
  const files = matchPath({ path: incidentsPath + '/:incidentId/files', caseSensitive: true }, path)
  const adminFiles = matchPath({ path: adminChatsPath + '/:adminChatId/files', caseSensitive: true }, path)
  const adminContext = matchPath({ path: adminChatsPath + '/:adminChatId/requests/:requestId/context', caseSensitive: true }, path)
  const incidentTitle = adminFiles ? 'Связанные файлы' : adminContext || context ? 'Обработанный контекст' :
    serviceChat ? 'Служебный просмотр чата' : files ? 'Файлы инцидента' :
    isIncidentPath(path) ? 'Просмотр инцидента' : undefined
  const cabinet = activeCabinet(account.role, profile ? profileReturnPath(account.role, from) : path)
  if (!cabinet) return denied
  return <AppLayout
    cabinet={cabinet}
    cabinets={cabinets[account.role]}
    user={account}
    sectionPanel={chats && <ChatSidebar user={account.user_id} id={chatId} onCreated={id => client.removeQueries({ queryKey: historyKey(account.user_id, id) })} />}
    pageTitle={chats ? chatTitle : profile ? 'Мой профиль' : incidentTitle}
    responsiveMenu={path === '/admin/settings' || path === '/admin/dlp/rules' ||
      [incidentsPath, adminChatsPath].includes(sectionPath(path))}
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
        { path: adminChatsPath, caseSensitive: true, element: <AdminChatJournalRoute />, children: [
          { path: ':adminChatId', caseSensitive: true, element: <AdminServiceChatRoute /> },
          { path: ':adminChatId/files', caseSensitive: true, element: <AdminChatFilesRoute /> },
          { path: ':adminChatId/requests/:requestId/context', caseSensitive: true, element: <AdminRequestContextRoute /> },
        ] },
        { path: incidentsPath, caseSensitive: true, element: <IncidentsRoute />, children: [
          { path: ':incidentId', caseSensitive: true, element: <IncidentDetailRoute /> },
          { path: ':incidentId/chat', caseSensitive: true, element: <IncidentChatRoute /> },
          { path: ':incidentId/context', caseSensitive: true, element: <IncidentContextRoute /> },
          { path: ':incidentId/files', caseSensitive: true, element: <IncidentFilesRoute /> },
        ] },
        ...sections.filter(section => !['/chats', '/files', '/skills', '/admin/knowledge', '/admin/settings', '/admin/dlp/rules', incidentsPath, adminChatsPath].includes(section.path)).map(({ path, title }) => ({
          path, caseSensitive: true, element: <section aria-label={title}>Раздел в разработке</section>,
        })),
      ] },
    ],
  },
  { path: '/403', element: denied },
  { path: '*', element: <NotFoundPage /> },
])
