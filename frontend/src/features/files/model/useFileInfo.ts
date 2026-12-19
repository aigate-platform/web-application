import { skipToken, useQuery } from '@tanstack/react-query'
import { filesApi, fileKey, type FileInfo } from '../api/filesApi'
import { ApiError } from '../../../api/errors'
import { needsRefresh } from '../lib/files'

const waiting: Array<() => void> = []
let active = 0
async function metadata(id: string, signal: AbortSignal) {
  if (active >= 4) await new Promise<void>(resolve => waiting.push(resolve))
  else active++
  try {
    signal.throwIfAborted()
    const info = await filesApi.info(id, signal)
    if (info.file_id !== id) throw new ApiError('invalid-response')
    return info
  } finally {
    const next = waiting.shift()
    if (next) next()
    else active--
  }
}

export function denied(error: unknown) {
  return error instanceof ApiError && [401, 403, 404].includes(error.status ?? 0)
}

export function useFileInfo(user: string, chat: string, id: string | undefined, tracking: boolean, initialData?: FileInfo) {
  const queryKey = fileKey(user, chat, id)
  return useQuery({
    initialData, initialDataUpdatedAt: 0, staleTime: 1000,
    queryKey, queryFn: id ? ({ signal }) => metadata(id, signal) : skipToken,
    retry: false, gcTime: 0,
    refetchInterval: q => {
      const file = q.state.data
      if (!file || q.state.error) return false
      return needsRefresh(file, tracking) ? 2000 : false
    },
  })
}
