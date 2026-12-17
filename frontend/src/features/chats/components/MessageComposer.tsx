import { useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react'
import { ArrowUpOutlined, PaperClipOutlined, ThunderboltOutlined } from '@ant-design/icons'
import { Button, Input } from 'antd'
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

  const { models, choice, select, busy, ready, job } = send
  const [text, setText] = useState(() => job?.phase === 'failed' && !job.messageId ? job.attempt?.body.text ?? '' : '')
  useLayoutEffect(() => {
    if (draft) {
      setText(draft.text)
      form.current?.querySelector('textarea')?.focus()
    }
  }, [draft])
  useLayoutEffect(() => {
    if (job?.phase === 'tracking' && job.attempt) setText('')
    if (job?.phase === 'failed' && !job.messageId && job.attempt) setText(job.attempt.body.text)
  }, [job?.phase, job?.attempt])
  const modelHint = models.isError ? 'Не удалось загрузить модели' :
    models.data && !ready && !busy && canWrite && !loadingChat ?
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
      if (await send.submit(text)) setText('')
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

  return <div ref={form} className={styles.composer}>
    <Input.TextArea aria-label="Сообщение" variant="borderless" autoSize={{ minRows: 1, maxRows: 6 }}
      value={text} onChange={event => setText(event.target.value)} onKeyDown={handleKey}
      disabled={loadingChat || !canWrite || pending || busy} placeholder={loadingChat || canWrite ? 'Напишите сообщение…' : 'Только для чтения'} />
    {modelHint && <div className={styles.hint}>{modelHint}
      {models.isError && <Button type="link" size="small" onClick={() => models.refetch()}>Повторить</Button>}
    </div>}
    <div className={styles.tools}>
      {fileControl ?? <Button aria-label="Файлы" disabled type="text" icon={<PaperClipOutlined />}>Файлы</Button>}
      {skillControl ?? <Button aria-label="Скиллы" disabled type="text" icon={<ThunderboltOutlined />}>Скиллы</Button>}
      <ModelSelector catalog={models.data} choice={choice} select={select}
        refresh={() => void models.refetch()} disabled={busy || pending || !send.writable || !models.data} />
      <Button disabled={disabled} onClick={submit} type="primary" shape="circle" aria-label="Отправить" icon={<ArrowUpOutlined />} />
    </div>
  </div>
}
