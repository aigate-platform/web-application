import {
  BarChartOutlined, FileTextOutlined, FolderOutlined, RobotOutlined, TeamOutlined,
  MessageOutlined, ThunderboltOutlined, BookOutlined, FileSearchOutlined,
  SafetyCertificateOutlined, SecurityScanOutlined, AuditOutlined, SettingOutlined,
} from '@ant-design/icons'
import type { Session } from '../../features/auth/api/authApi'

type Role = Session['account']['role']

export const workspace = [
  { path: '/chats', title: 'Мои чаты', icon: MessageOutlined },
  { path: '/projects', title: 'Проекты', icon: FolderOutlined },
  { path: '/files', title: 'Файлы', icon: FileTextOutlined },
  { path: '/skills', title: 'Скиллы', icon: ThunderboltOutlined },
  { path: '/usage', title: 'Расход и лимиты', icon: BarChartOutlined },
]

export const incidentsPath = '/security/incidents'
export const adminChatsPath = '/admin/chats'
const incidents = { path: incidentsPath, title: 'Инциденты ИБ', icon: SafetyCertificateOutlined }

const managementGroups = [
  { title: 'АДМИНИСТРИРОВАНИЕ', sections: [
    { path: '/admin/usage', title: 'Статистика', icon: BarChartOutlined },
    { path: '/admin/users', title: 'Пользователи', icon: TeamOutlined },
    { path: '/admin/models', title: 'Модели', icon: RobotOutlined },
    { path: '/admin/knowledge', title: 'База знаний', icon: BookOutlined },
    { path: '/admin/settings', title: 'Настройки', icon: SettingOutlined },
  ] },
  { title: 'БЕЗОПАСНОСТЬ', sections: [
    incidents,
    { path: '/admin/dlp/rules', title: 'Правила DLP', icon: SecurityScanOutlined },
    { path: '/admin/audit', title: 'Журнал аудита', icon: AuditOutlined },
    { path: adminChatsPath, title: 'Журнал чатов', icon: FileSearchOutlined },
  ] },
]

export type Section = (typeof workspace)[number]

export const administration = managementGroups.flatMap(group => group.sections)
export const sections = [...workspace, ...administration]

export interface Cabinet {
  title: string
  sections: Section[]
  groups?: { title: string, sections: Section[] }[]
  home: string
}

const work = { title: 'Рабочий кабинет', sections: workspace, home: '/chats' }
const security = { title: 'Безопасность', sections: [incidents], home: incidents.path }
const management = { title: 'Управление', sections: administration, groups: managementGroups, home: '/admin/usage' }

export const cabinets = {
  user: [work],
  moderator: [work, security],
  administrator: [work, management],
} satisfies Record<Role, Cabinet[]>

export function profileReturnPath(role: Role, from: unknown) {
  if (isIncidentPath(from) && activeCabinet(role, from)) return from
  const section = sections.find(item => item.path === from)
  if (section && activeCabinet(role, section.path)) return section.path
  return role === 'administrator' ? management.home : work.home
}

export function isChatPath(path: unknown): path is string {
  return typeof path === 'string' && /^\/chats\/[^/?#\\]+$/.test(path)
    && !/^\/chats\/(?:\.|%2e){1,2}$/i.test(path)
}

export function isIncidentPath(path: unknown): path is string {
  return typeof path === 'string' && /^\/security\/incidents\/[^/?#\\]+(?:\/(?:chat|context|files))?$/.test(path)
    && !/^\/security\/incidents\/(?:\.|%2e){1,2}(?:\/|$)/i.test(path)
}

export function isAdminChatPath(path: unknown): path is string {
  return typeof path === 'string' && /^\/admin\/chats\/[^/?#\\]+(?:\/(?:files|requests\/[^/?#\\]+\/context))?$/.test(path)
    && !/\/(?:\.|%2e){1,2}(?:\/|$)/i.test(path)
}

export function sectionPath(path: string) {
  return isChatPath(path) ? '/chats' : isIncidentPath(path) ? incidentsPath : isAdminChatPath(path) ? adminChatsPath : path
}

export function activeCabinet(role: Role, pathname: string): Cabinet | undefined {
  const path = sectionPath(pathname.replace(/\/+$/, ''))
  return cabinets[role].find(cabinet => cabinet.sections.some(section => section.path === path))
}
