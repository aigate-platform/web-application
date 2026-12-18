import { filesApi, type FileInfo, type Project } from '../api/filesApi'
import { inScope } from '../lib/files'
import { denied } from './useFileInfo'

export const matchesName = (name: string, search: string) =>
  name.toLocaleLowerCase('ru').includes(search.trim().toLocaleLowerCase('ru'))

type Task = { id: string, cursor?: string }
type Result = { id: string, items: FileInfo[], next?: string, revoked?: boolean }

// Prefer projects not visited yet, then rotate through their independent cursors.
export function nextBatch(projects: Project[], pages: Result[][]): Task[] | undefined {
  const pending = new Map<string, Task>()
  for (const project of projects) pending.set(project.project_id, { id: project.project_id })
  for (const page of pages) {
    for (const { id, next } of page) {
      if (pending.delete(id) && next) pending.set(id, { id, cursor: next })
    }
  }
  return pending.size ? [...pending.values()].slice(0, 3) : undefined
}

export async function fetchBatch(tasks: Task[], signal: AbortSignal): Promise<Result[]> {
  const results = await Promise.allSettled(tasks.map(async ({ id, cursor }): Promise<Result> => {
    try {
      const page = await filesApi.list({ project_id: id }, cursor, signal)
      return { id, items: page.items.filter(file => inScope(file, '', id)),
        next: page.next_cursor !== cursor ? page.next_cursor : undefined }
    } catch (error) {
      if (!denied(error)) throw error
      return { id, items: [], revoked: true }
    }
  }))
  return results.map(result => {
    if (result.status === 'rejected') throw result.reason
    return result.value
  })
}

export function projectRows(projects: Project[], pages: Result[][]) {
  const allowed = new Set(projects.map(project => project.project_id))
  const revoked = new Set(pages.flat().filter(result => result.revoked).map(result => result.id))
  const rows = new Map<string, FileInfo>()
  for (const page of pages) {
    for (const { id, items } of page) {
      if (!allowed.has(id) || revoked.has(id)) continue
      for (const file of items) rows.set(file.file_id, file)
    }
  }
  return { rows, revoked }
}
