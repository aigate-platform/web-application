import type { components } from '../../../api/generated/schema'

export function serviceChatProjectName(chat: Pick<components['schemas']['ServiceChat'], 'project_id' | 'project_name'>) {
  return chat.project_id ? chat.project_name?.trim() || chat.project_id : null
}
