import type { QueryClient } from '@tanstack/react-query'
import { filesApi, fileKey, type FileInfo, type Settings } from '../api/filesApi'
import { inScope, uploadError, validate } from '../lib/files'
import { ApiError } from '../../../api/errors'
import type { SkillChoice } from '../../skills/api/skillsApi'

export interface Attachment {
  key: string
  file?: File
  info?: FileInfo
  controller?: AbortController
  error?: string
}
export interface Draft {
  text: string
  items: Attachment[]
  skills: SkillChoice[]
  pending?: string
  notice?: string
  project?: string | null
}

export function createDrafts(client: QueryClient, user: string, emit: () => void, deny: (id: string) => void) {
  const deleted = new Set<string>()
  const unavailableSkills = new Set<string>()
  const drafts = new Map<string, Draft>()
  const workers = new WeakMap<Draft, number>()
  function get(id: string): Draft {
    let draft = drafts.get(id)
    if (!draft) {
      draft = { text: '', items: [], skills: [] }
      drafts.set(id, draft)
    }
    return draft
  }

  // Each worker claims one item synchronously. Removing a card invalidates even a late response.
  async function upload(id: string, draft: Draft) {
    async function worker() {
      while (drafts.get(id) === draft) {
        const item = draft.items.find(i => i.file && !i.controller && !i.error)
        if (!item?.file) return
        const controller = new AbortController()
        item.controller = controller
        emit()
        try {
          const info = await filesApi.upload(id, item.file, controller.signal)
          if (controller.signal.aborted) continue
          if (!info.file_id || !inScope(info, id, draft.project, true)) throw new ApiError('invalid-response')
          item.info = info
          item.file = undefined
          client.setQueryData(fileKey(user, id, info.file_id), info)
        } catch (error) {
          if (controller.signal.aborted) continue
          if (error instanceof ApiError && (error.status === 404 || error.dto?.code === 'ACCESS_REVOKED')) {
            deny(id)
            return
          }
          item.error = uploadError(error)
        } finally {
          item.controller = undefined
          emit()
        }
      }
    }
    const capacity = 3 - (workers.get(draft) ?? 0)
    await Promise.all(Array.from({ length: capacity }, async () => {
      workers.set(draft, (workers.get(draft) ?? 0) + 1)
      try {
        await worker()
      } finally {
        workers.set(draft, workers.get(draft)! - 1)
      }
    }))
  }

  function clear(id: string) {
    const draft = drafts.get(id)
    drafts.delete(id)
    draft?.items.forEach(item => item.controller?.abort())
    client.removeQueries({ queryKey: fileKey(user, id) })
  }

  return {
    get, clear,
    removed: (id: string) => deleted.has(id),
    skillUnavailable: (id: string) => unavailableSkills.has(id),
    forgetSkill(id: string) {
      if (unavailableSkills.has(id)) return
      unavailableSkills.add(id)
      emit()
    },
    renameSkill({ skill_id, name }: SkillChoice) {
      for (const draft of drafts.values())
        draft.skills = draft.skills.map(skill => skill.skill_id === skill_id ? { skill_id, name } : skill)
      emit()
    },
    setSkills(id: string, skills: readonly SkillChoice[]) {
      const draft = get(id)
      if (draft.pending) return
      const unique = new Map(skills.map(({ skill_id, name }) => [skill_id, { skill_id, name }]))
      draft.skills = [...unique.values()]
      emit()
    },
    forget(fileId: string) {
      deleted.add(fileId)
      for (const draft of drafts.values()) {
        if (!draft.items.some(i => i.info?.file_id === fileId)) continue
        draft.items = draft.items.filter(i => i.info?.file_id !== fileId)
        draft.notice = 'Удалённый файл исключён из черновика.'
      }
      client.removeQueries({ predicate: q => q.queryKey[0] === 'files' && q.queryKey[1] === user &&
        q.queryKey[3] === fileId })
      void client.invalidateQueries({ queryKey: ['fileLists', user] })
      emit()
    },
    attach(id: string, files: FileInfo[], max: number, project?: string | null) {
      const draft = get(id)
      const existing = new Set(draft.items.map(item => item.info?.file_id))
      if (!id || draft.pending || !files.length || draft.items.length + files.length > max ||
          new Set(files.map(f => f.file_id)).size !== files.length ||
          files.some(f => deleted.has(f.file_id) || existing.has(f.file_id) || !inScope(f, id, project))) return false
      draft.project = project
      draft.notice = undefined
      for (const info of files) {
        draft.items.push({ key: crypto.randomUUID(), info })
        client.setQueryData(fileKey(user, id, info.file_id), info)
      }
      emit()
      return true
    },

    add(id: string, files: File[], settings: Settings, project?: string | null) {
      const draft = get(id)
      if (draft.pending || !files.length) return
      const accepted: File[] = []
      const errors = new Set<string>()
      for (const file of files) {
        const problem = validate([file], draft.items.length + accepted.length, settings)
        if (problem) errors.add(problem)
        else accepted.push(file)
      }
      const batchError = validate(accepted, draft.items.length, settings)
      draft.notice = batchError ?? (Array.from(errors).join(' · ') || undefined)
      if (accepted.length && !batchError) {
        draft.project = project
        draft.items.push(...accepted.map(file => ({ key: crypto.randomUUID(), file })))
        if (id) void upload(id, draft)
      }
      emit()
    },
    remove(id: string, item: Attachment) {
      const draft = get(id)
      if (draft.pending) return
      draft.notice = undefined
      draft.items = draft.items.filter(i => i !== item)
      item.controller?.abort()
      emit()
    },
    retry(id: string, item: Attachment) {
      const draft = get(id)
      if (!id || draft.pending || !item.error || !item.file) return
      item.error = undefined
      void upload(id, draft)
    },
    async prepare(id: string, create?: () => Promise<string>) {
      const draft = get(id)
      if (draft.pending || draft.items.some(i => i.error || (id && !i.info))) return
      draft.pending = id ? 'Отправляем сообщение…' : 'Создаём чат…'
      draft.notice = undefined
      emit()
      let target = id
      try {
        if (!target) {
          if (!create) return
          target = await create()
          if (!target) {
            draft.notice = 'Не удалось создать доступный для записи чат. Проверьте список чатов.'
            return
          }
          if (drafts.get(id) !== draft) return
          drafts.delete(id)
          drafts.set(target, draft)
          if (draft.items.length) {
            draft.pending = 'Загружаем вложения…'
            const count = draft.items.length
            await upload(target, draft)
            if (draft.items.length !== count) return
          }
        }
        if (drafts.get(target) !== draft || draft.items.some(i => !i.info || deleted.has(i.info.file_id))) return
        return { target, ids: draft.items.map(i => i.info!.file_id) }
      } catch (error) {
        draft.notice = error instanceof ApiError && error.status && error.status < 500 && error.status !== 408
          ? 'Не удалось создать чат.' : 'Создание чата не подтверждено. Перед повтором проверьте список чатов.'
      } finally {
        draft.pending = undefined
        emit()
      }
    },
    accepted(id: string, ids: string[], text: string, skillIds: string[] = []) {
      const draft = drafts.get(id)
      if (draft) {
        draft.items = draft.items.filter(i => !i.info || !ids.includes(i.info.file_id))
        draft.skills = draft.skills.filter(skill => !skillIds.includes(skill.skill_id))
        if (draft.text === text) draft.text = ''
        draft.notice = undefined
      }
      void client.invalidateQueries({ queryKey: fileKey(user, id) })
    },
    async restore(id: string, ids: string[], text: string, project?: string | null, skills?: SkillChoice[]) {
      const draft = get(id)
      if (draft.pending || draft.items.some(i => i.controller)) return
      draft.pending = 'Проверяем вложения…'
      emit()
      try {
        const items = await Promise.all(ids.map(async fileId => {
          const info = await filesApi.info(fileId)
          if (fileId !== info.file_id || !inScope(info, id, project)) throw new Error()
          return { key: crypto.randomUUID(), info }
        }))
        if (drafts.get(id) !== draft || ids.some(fid => deleted.has(fid))) return
        draft.items.forEach(i => i.controller?.abort())
        draft.text = text
        draft.items = items
        if (skills) draft.skills = skills
        draft.project = project
        draft.notice = undefined
        items.forEach(({ info }) => client.setQueryData(fileKey(user, id, info.file_id), info))
      } catch {
        draft.notice = 'Не удалось восстановить вложения. Проверьте доступ к файлам.'
      } finally {
        draft.pending = undefined
        emit()
      }
    },
    dispose() {
      deleted.clear()
      unavailableSkills.clear()
      for (const id of drafts.keys()) clear(id)
      client.removeQueries({ queryKey: ['fileLists', user] })
      client.removeQueries({ queryKey: ['files', user] })
    },
  }
}
