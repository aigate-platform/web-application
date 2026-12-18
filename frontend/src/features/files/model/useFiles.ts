import { infiniteQueryOptions, useInfiniteQuery } from '@tanstack/react-query'
import { ApiError } from '../../../api/errors'
import { filesApi, type ScopeFilter, type FileInfo, type Project } from '../api/filesApi'
import { inScope } from '../lib/files'
import { nextFileCursor } from './filePages'

export function canDelete(info: FileInfo, project?: Project) {
  return project ? info.scope.kind === 'project' && info.scope.project_id === project.project_id &&
    (project.my_role === 'editor' || project.my_role === 'owner') : info.scope.kind === 'personal'
}

export function fileListOptions(user: string, scope?: ScopeFilter | null) {
  return infiniteQueryOptions({
    queryKey: ['fileLists', user, scope === null ? 'without-chat' : scope ?? null],
    enabled: scope !== null,
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => {
      if (scope === null) throw new ApiError('invalid-request')
      return filesApi.list(scope, pageParam, signal)
    },
    getNextPageParam: nextFileCursor,
    gcTime: 0, retry: false, refetchOnMount: 'always',
  })
}

export function useFiles(user: string, scope?: ScopeFilter | null) {
  const query = useInfiniteQuery(fileListOptions(user, scope))
  const rows = new Map<string, FileInfo>()
  for (const page of query.data?.pages ?? []) {
    for (const info of page.items) {
      if (scope ? inScope(info, scope.chat_id ?? '', scope.project_id) : info.scope.kind === 'personal')
        rows.set(info.file_id, info)
    }
  }
  return { query, rows }
}
