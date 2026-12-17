import {
  BarChartOutlined, FileTextOutlined, FolderOutlined, RobotOutlined, TeamOutlined,
  MessageOutlined, ThunderboltOutlined, BookOutlined, CommentOutlined,
  SafetyCertificateOutlined, SettingOutlined,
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

const incidents = {
  path: '/security/incidents', title: 'Инциденты ИБ', icon: SafetyCertificateOutlined,
}

export const administration = [
  { path: '/admin/usage', title: 'Расход и лимиты', icon: BarChartOutlined },
  { path: '/admin/users', title: 'Пользователи', icon: TeamOutlined },
  { path: '/admin/models', title: 'Модели', icon: RobotOutlined },
  { path: '/admin/knowledge', title: 'База знаний', icon: BookOutlined },
  { path: '/admin/chats', title: 'Чаты сотрудников', icon: CommentOutlined },
  incidents,
  { path: '/admin/settings', title: 'Настройки', icon: SettingOutlined },
  { path: '/admin/audit', title: 'Журнал аудита', icon: FileTextOutlined },
]

export type Section = (typeof workspace)[number]

export const sections = [...workspace, ...administration]

export interface Cabinet {
  title: string
  sections: Section[]
  home: string
}

const work = { title: 'Рабочий кабинет', sections: workspace, home: '/chats' }
const security = { title: 'Безопасность', sections: [incidents], home: incidents.path }
const management = { title: 'Управление', sections: administration, home: '/admin/usage' }

export const cabinets = {
  user: [work],
  moderator: [work, security],
  administrator: [work, management],
} satisfies Record<Role, Cabinet[]>

export function profileReturnPath(role: Role, from: unknown) {
  const section = sections.find(item => item.path === from)
  if (section && activeCabinet(role, section.path)) return section.path
  return role === 'administrator' ? management.home : work.home
}

export function isChatPath(path: unknown): path is string {
  return typeof path === 'string' && /^\/chats\/[^/?#\\]+$/.test(path)
    && !/^\/chats\/(?:\.|%2e){1,2}$/i.test(path)
}

export function activeCabinet(role: Role, pathname: string) {
  const path = pathname.replace(/\/+$/, '')
  return cabinets[role].find(cabinet => cabinet.sections.some(section => section.path === (isChatPath(path) ? '/chats' : path)))
}
