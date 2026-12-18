import { useInfiniteQuery } from '@tanstack/react-query'
import { filesApi, type ScopeFilter, type FileInfo, type Project } from '../api/filesApi'
import { inScope } from '../lib/files'
import { nextFileCursor } from './filePages'

export function canDelete(info: FileInfo, project?: Project) {
  return project ? info.scope.kind === 'project' && info.scope.project_id === project.project_id &&
    (project.my_role === 'editor' || project.my_role === 'owner') : info.scope.kind === 'personal'
}

export function useFiles(user: string, scope?: ScopeFilter) {
  const query = useInfiniteQuery({
    queryKey: ['fileLists', user, scope ?? null],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => filesApi.list(scope, pageParam, signal),
    getNextPageParam: nextFileCursor,
    gcTime: 0, retry: false, refetchOnMount: 'always',
  })
  const rows = new Map<string, FileInfo>()
  for (const page of query.data?.pages ?? []) {
    for (const info of page.items) {
      if (scope ? inScope(info, scope.chat_id ?? '', scope.project_id) : info.scope.kind === 'personal')
        rows.set(info.file_id, info)
    }
  }
  return { query, rows }
}
