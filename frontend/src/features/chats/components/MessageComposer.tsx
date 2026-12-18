import { useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react'
import { ArrowUpOutlined } from '@ant-design/icons'
import { AttachmentList, FilePickerButton } from '../../files/components/AttachmentList'
import { SkillPickerButton, SkillTags } from '../../skills/components/SkillPicker'
import { Button, Input, Spin } from 'antd'
import { ModelSelector } from './ModelSelector'
import type { useSendMessage } from '../model/useSendMessage'
import styles from './MessageComposer.module.css'

interface MessageComposerProps {
  canWrite: boolean
  loadingChat?: boolean
  send: ReturnType<typeof useSendMessage>
  fileControl?: React.ReactNode
  skillControl?: React.ReactNode
  draft?: { text: string }
}

type RetryQuery = { isError: boolean, isFetching: boolean, refetch: () => unknown }

export function ComposerRequestErrors({ settings, models }: { settings?: RetryQuery, models: RetryQuery }) {
  const errors = [
    { query: settings, text: 'Не удалось получить ограничения файлов', label: 'Повторить загрузку ограничений файлов' },
    { query: models, text: 'Не удалось загрузить модели', label: 'Повторить загрузку моделей' },
  ]
  if (!errors.some(({ query }) => query?.isError)) return null
  return <div className={styles.hint} role="alert">
    {errors.map(({ query, text, label }) => query?.isError && <div key={label} className={styles.requestError}>
      <span>{text}</span>
      <Button type="link" size="small" aria-label={label}
        loading={query.isFetching} onClick={() => void query.refetch()}>Повторить</Button>
    </div>)}
  </div>
}

export function MessageComposer({ canWrite, loadingChat, send, fileControl, skillControl, draft }: MessageComposerProps) {
  const form = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => {
    const node = form.current!
    const container = node.parentElement!
    const measure = () => container.style.setProperty('--composer-height', node.offsetHeight + 'px')
    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(node, { box: 'border-box' })
    return () => {
      observer.disconnect()
      container.style.removeProperty('--composer-height')
    }
  }, [])

  const { models, choice, select, busy, ready } = send
  const { id, store, limits, settings } = send
  const { items, pending: stage, notice } = send.draft
  // Keep typing local so each keystroke doesn't rerender the history and both sidebars.
  const [text, setText] = useState(send.draft.text)
  useLayoutEffect(() => setText(send.draft.text), [send.draft, send.draft.text])
  useLayoutEffect(() => {
    if (draft) form.current?.querySelector('textarea')?.focus()
  }, [draft])
  const modelHint = !models.isError && models.data && !send.modelReady && !busy && canWrite && !loadingChat ?
      !models.data.auto_available && !models.data.items.some(m => m.available) ? 'Нет доступных моделей' :
        choice ? 'Выбранная модель недоступна. Выберите другую модель.' : 'Выберите модель для отправки' : ''
  const [pending, setPending] = useState(false)
  const locked = useRef(false)
  const disabled = !ready || pending || !text.trim()

  async function submit() {
    if (disabled || locked.current) return
    locked.current = true
    setPending(true)
    try {
      await send.submit(text)
    } finally {
      locked.current = false
      setPending(false)
    }
  }

  function handleKey(event: KeyboardEvent<HTMLTextAreaElement>) {
    if (event.key !== 'Enter' || event.shiftKey || event.nativeEvent.isComposing ||
        event.nativeEvent.keyCode === 229) return
    event.preventDefault()
    if (!event.repeat) void submit()
  }

  const blocked = pending || busy || !send.writable
  return <div ref={form} className={styles.composer}>
    {canWrite && !loadingChat && <>
      <AttachmentList items={items} user={send.currentUserId} chat={id} disabled={blocked}
        remove={item => store.drafts.remove(id, item)} retry={item => store.drafts.retry(id, item)} />
      {send.managedSkills && <SkillTags selected={send.draft.skills} disabled={blocked}
        unavailable={store.drafts.skillUnavailable}
        remove={skillId => send.chooseSkills(send.draft.skills.filter(skill => skill.skill_id !== skillId))} />}
      {(send.unavailableSkill || send.skillError) && <div role="alert" className={styles.hint}>
        {send.unavailableSkill ? 'Уберите недоступные скиллы перед отправкой.' : send.skillError}
      </div>}
      {stage && <div className={styles.hint} role="status"><Spin size="small" /> {stage}</div>}
      {(notice || send.filesError) && <div role="alert" className={styles.hint}>{notice || send.filesError}</div>}
    </>}
    <ComposerRequestErrors settings={canWrite && !loadingChat ? settings : undefined} models={models} />
    <Input.TextArea aria-label="Сообщение" variant="borderless" autoSize={{ minRows: 1, maxRows: 6 }}
      value={text} onChange={event => {
        send.draft.text = event.target.value
        setText(event.target.value)
      }} onKeyDown={handleKey}
      disabled={loadingChat || !canWrite || pending || busy} placeholder={loadingChat || canWrite ? 'Напишите сообщение…' : 'Только для чтения'} />
    {modelHint && <div className={styles.hint}>{modelHint}</div>}
    <div className={styles.tools}>
      {fileControl ?? <FilePickerButton settings={limits} disabled={blocked} add={send.add}
        user={send.currentUserId} chat={id} project={send.projectId} count={items.length}
        attached={items.flatMap(item => item.info?.file_id ?? [])}
        attach={files => !!limits && store.drafts.attach(id, files, limits.file_limits.max_attachments, send.projectId)} />}
      {skillControl ?? <SkillPickerButton user={send.currentUserId} selected={send.draft.skills}
        unavailable={store.drafts.skillUnavailable} apply={send.chooseSkills} disabled={blocked || !send.managedSkills} />}
      <ModelSelector catalog={models.data} choice={choice} select={select}
        refresh={() => void models.refetch()} disabled={busy || pending || !send.writable || !models.data} />
      <Button disabled={disabled} onClick={submit} type="primary" shape="circle" aria-label="Отправить" icon={<ArrowUpOutlined />} />
    </div>
  </div>
}
