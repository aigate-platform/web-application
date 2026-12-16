import {
  AppstoreOutlined, BarChartOutlined, FileTextOutlined, FolderOutlined,
  MessageOutlined, ThunderboltOutlined,
} from '@ant-design/icons'

export const workspace = [
  { path: '/chats', title: 'Мои чаты', icon: MessageOutlined },
  { path: '/projects', title: 'Проекты', icon: FolderOutlined },
  { path: '/files', title: 'Файлы', icon: FileTextOutlined },
  { path: '/skills', title: 'Скиллы', icon: ThunderboltOutlined },
]

export const administration = [
  { path: '/admin/usage', title: 'Использование и лимиты', icon: BarChartOutlined },
  { path: '/admin/users', title: 'Пользователи', icon: AppstoreOutlined },
  { path: '/admin/models', title: 'Модели', icon: MessageOutlined },
  { path: '/admin/audit', title: 'Журнал аудита', icon: FileTextOutlined },
]

export type Section = (typeof workspace)[number]
