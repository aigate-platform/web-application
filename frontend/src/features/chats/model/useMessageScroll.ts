import { useLayoutEffect, useRef } from 'react'

export function useMessageScroll() {
  const ref = useRef<HTMLDivElement>(null)
  const anchor = useRef<{ node: HTMLElement, offset: number } | null>(null)
  const atBottom = useRef(true)

  function remember() {
    const box = ref.current
    if (!box) return
    atBottom.current = box.scrollHeight - box.clientHeight - box.scrollTop < 3
    const top = box.getBoundingClientRect().top
    // Articles are in DOM order. Avoid measuring every loaded row on scroll.
    const rows = box.getElementsByTagName('article')
    let low = 0
    let high = rows.length
    while (low < high) {
      const mid = Math.floor((low + high) / 2)
      if (rows[mid]!.getBoundingClientRect().bottom <= top) low = mid + 1
      else high = mid
    }
    const node = rows[low]
    anchor.current = node ? { node, offset: node.getBoundingClientRect().top - top } : null
  }

  useLayoutEffect(() => {
    const box = ref.current!
    box.scrollTop = box.scrollHeight
    remember()
    const observer = new ResizeObserver(() => {
      if (atBottom.current) box.scrollTop = box.scrollHeight
      remember()
    })
    observer.observe(box)
    return () => observer.disconnect()
  }, [])

  useLayoutEffect(() => {
    const box = ref.current!
    const saved = anchor.current
    if (saved && box.contains(saved.node)) {
      box.scrollTop += saved.node.getBoundingClientRect().top - box.getBoundingClientRect().top - saved.offset
    } else if (atBottom.current) {
      box.scrollTop = box.scrollHeight
    }
    remember()
  })

  return { ref, onScroll: remember }
}
