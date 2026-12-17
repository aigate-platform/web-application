import { useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react'
import { ArrowUpOutlined, DownOutlined, PaperClipOutlined, ThunderboltOutlined } from '@ant-design/icons'
import { Button, Input } from 'antd'
import styles from './MessageComposer.module.css'

interface MessageComposerProps {
  canWrite: boolean
  loadingChat?: boolean
  // The host will supply this callback when sending is available.
  onSend?: (text: string) => Promise<boolean>
}

export function MessageComposer({ canWrite, loadingChat, onSend }: MessageComposerProps) {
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

  const [text, setText] = useState('')
  const [pending, setPending] = useState(false)
  const locked = useRef(false)
  const disabled = loadingChat || !canWrite || !onSend || pending || !text.trim()

  async function submit() {
    if (disabled || locked.current || !onSend) return
    locked.current = true
    setPending(true)
    try {
      if (await onSend(text)) setText('')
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
      disabled={loadingChat || !canWrite || pending} placeholder={loadingChat || canWrite ? 'Напишите сообщение…' : 'Только для чтения'} />
    <div className={styles.tools}>
      <Button aria-label="Файлы" disabled type="text" icon={<PaperClipOutlined />}>Файлы</Button>
      <Button aria-label="Скиллы" disabled type="text" icon={<ThunderboltOutlined />}>Скиллы</Button>
      <Button aria-label="Модель: Авто" disabled type="text">Модель: Авто <DownOutlined /></Button>
      <Button disabled={disabled} onClick={submit} type="primary" shape="circle" aria-label="Отправить" icon={<ArrowUpOutlined />} />
    </div>
  </div>
}
