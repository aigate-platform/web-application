import { useEffect, useState } from 'react'
import { filePage, FILE_PAGE_SIZE } from './filePages'

export function useFilePages<T>(files: readonly T[], { search = '', more, busy, failed, load }: {
  search?: string, more: boolean, busy: boolean, failed: boolean, load: () => unknown
}) {
  const [position, setPosition] = useState({ search, index: 0 })
  const requested = position.search === search ? position.index : 0
  const page = filePage(files, requested)
  const searching = !!search
  const hasNext = page.hasCachedNext || more
  useEffect(() => {
    if (position.search !== search || (!more && !busy && position.index > page.index))
      setPosition({ search, index: page.index })
  }, [position.search, position.index, search, page.index, more, busy])
  useEffect(() => {
    // A project batch can return fewer than ten accessible files.
    if (!searching && more && !busy && !failed && files.length < (requested + 1) * FILE_PAGE_SIZE) void load()
  }, [searching, more, busy, failed, files.length, requested, load])
  return {
    ...page, hasNext, busy,
    nextLabel: searching && !page.hasCachedNext ? 'Продолжить поиск' : 'Далее',
    back: () => setPosition({ search, index: Math.max(0, page.index - 1) }),
    next: () => {
      if (!hasNext || (busy && !page.hasCachedNext)) return
      if (!searching || page.hasCachedNext || page.items.length === FILE_PAGE_SIZE)
        setPosition({ search, index: page.index + 1 })
      if (searching && !page.hasCachedNext) void load()
    },
  }
}
