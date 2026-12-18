import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../../api/errors'
import { filesApi } from '../../files/api/filesApi'
import { inScope, validate } from '../../files/lib/files'
import { skillsApi, type SkillChoice } from '../../skills/api/skillsApi'
import { skillInfoKey } from '../../skills/model/useSkillCatalog'
import { useChatGeneration } from './ChatGenerationProvider'
import { useModels } from './useModels'
import { running } from './generationStore'
import { available } from '../lib/generation'
import type { Choice, Send } from '../api/chatsApi'

export interface SendOptions {
  currentUserId: string
  chatId?: string
  canWrite: boolean
  loadingChat?: boolean
  activeRequestId?: string | null
  createChat?: () => Promise<string>
  projectId?: string | null
  skillIds?: Send['skill_ids']
}

export function useSendMessage(props: SendOptions) {
  const { currentUserId, chatId, canWrite, loadingChat, activeRequestId, createChat } = props
  const store = useChatGeneration()
  const client = useQueryClient()
  const models = useModels(currentUserId)
  const drafts = store.drafts
  const id = chatId ?? ''
  const job = store.job(id)
  const draft = drafts.get(id)
  const [skillError, setSkillError] = useState('')
  const skillIds = [...new Set(props.skillIds ?? draft.skills.map(skill => skill.skill_id))]
  const unavailableSkill = skillIds.some(drafts.skillUnavailable)
  const settings = useQuery({
    queryKey: ['clientSettings', currentUserId],
    queryFn: ({ signal }) => filesApi.settings(signal),
    enabled: canWrite && !loadingChat, staleTime: 60_000, retry: false,
  })
  useEffect(() => {
    if (id && !loadingChat && !canWrite && draft.pending) drafts.clear(id)
    if (id) store.resume(id, activeRequestId)
  }, [store, id, activeRequestId, loadingChat, canWrite, draft, drafts])
  const choice: Choice | undefined = store.choice(id) ??
    (models.data?.auto_available ? { mode: 'auto' } : undefined)
  const select = (value: Choice) => store.choose(id, value)
  const busy = !!draft.pending || running(job) || (!!activeRequestId && !store.finished(activeRequestId))
  const writable = canWrite && !loadingChat && job?.phase !== 'denied'
  const modelReady = writable && !!(id || createChat) && !busy && !models.isError && available(models.data, choice)
  const limits = settings.isError ? undefined : settings.data
  const filesError = limits && draft.items.length ?
    validate(draft.items.flatMap(i => i.file ? [i.file] : []), draft.items.filter(i => i.info).length, limits) : undefined
  const ready = modelReady && !filesError && !unavailableSkill && (!draft.items.length || (!!limits &&
    draft.items.every(i => !i.error && (!id || (i.info && inScope(i.info, id, props.projectId, true))))))
  const add = (files: File[]) => {
    if (writable && !busy && limits) drafts.add(id, files, limits, props.projectId)
  }
  async function submit(text: string) {
    if (!ready || !choice || !text.trim()) return false
    setSkillError('')
    if (skillIds.length) {
      const results = await Promise.allSettled(skillIds.map(skillId => client.fetchQuery({
        queryKey: skillInfoKey(currentUserId, skillId), retry: false,
        queryFn: async ({ signal }) => {
          const skill = await skillsApi.info(skillId, signal)
          if (skill.skill_id !== skillId) throw new ApiError('invalid-response')
          return skill
        },
      })))
      let failed = false
      results.forEach((result, index) => {
        if (result.status === 'fulfilled') return
        const error: unknown = result.reason
        if (error instanceof ApiError && (error.status === 403 || error.status === 404))
          drafts.forgetSkill(skillIds[index]!)
        else failed = true
      })
      if (failed) setSkillError('Не удалось проверить выбранные скиллы. Повторите отправку.')
      if (failed || skillIds.some(drafts.skillUnavailable) || drafts.get(id) !== draft) return false
    }
    const prepared = await drafts.prepare(id, createChat && (async () => {
      const target = await createChat()
      if (target) store.moveChoice(target, choice)
      return target
    }))
    if (!prepared) return false
    const { target, ids } = prepared
    if (id) store.choose(target, choice)
    return store.send(target, { text, model: choice, file_ids: ids, skill_ids: skillIds }, writable)
  }
  const chooseSkills = (skills: SkillChoice[]) => {
    if (!writable || busy || props.skillIds) return
    setSkillError('')
    drafts.setSkills(id, skills)
  }
  const restore = (body: Send) => drafts.restore(id, body.file_ids, body.text, props.projectId, body.skill_ids.map(skill_id => ({
    skill_id,
    name: client.getQueryData<SkillChoice>(skillInfoKey(currentUserId, skill_id))?.name ??
      draft.skills.find(skill => skill.skill_id === skill_id)?.name ?? 'Скилл',
  })))
  return { job, store, models, choice, select, busy, writable, ready, submit, id, modelReady,
    draft, settings, limits, filesError, add, currentUserId, projectId: props.projectId, restore, chooseSkills,
    managedSkills: props.skillIds === undefined, skillError, unavailableSkill }
}
