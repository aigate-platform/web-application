export const FILE_PAGE_SIZE = 10

export function filePage<T>(files: readonly T[], requested: number) {
  const index = Math.min(requested, Math.max(0, Math.ceil(files.length / FILE_PAGE_SIZE) - 1))
  const end = (index + 1) * FILE_PAGE_SIZE
  return { index, items: files.slice(end - FILE_PAGE_SIZE, end), hasCachedNext: files.length > end }
}

export function nextFileCursor(
  page: { next_cursor?: string | null }, _pages: unknown, _cursor: unknown, visited: (string | undefined)[],
) {
  const cursor = page.next_cursor
  return cursor && !visited.includes(cursor) ? cursor : undefined
}
