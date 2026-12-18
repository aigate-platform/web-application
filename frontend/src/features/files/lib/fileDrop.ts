import type { DragEvent } from 'react'

type DropEvent = DragEvent<HTMLDivElement>

// React portals bubble through the component tree even outside the chat DOM.
export function fileDropHandlers(enabled: boolean, show: (active: boolean) => void, add: (files: File[]) => void) {
  function accepts(event: DropEvent) {
    return event.currentTarget.contains(event.target as Node) && event.dataTransfer.types.includes('Files')
  }
  function hover(event: DropEvent) {
    if (!accepts(event)) return
    event.preventDefault()
    event.dataTransfer.dropEffect = enabled ? 'copy' : 'none'
    show(enabled)
  }
  return {
    onDragEnter: hover,
    onDragOver: hover,
    onDragLeave(event: DropEvent) {
      if (!event.currentTarget.contains(event.relatedTarget as Node)) show(false)
    },
    onDragEnd: () => show(false),
    onDrop(event: DropEvent) {
      show(false)
      if (!accepts(event)) return
      event.preventDefault()
      if (enabled && event.dataTransfer.files.length) add(Array.from(event.dataTransfer.files))
    },
  }
}
