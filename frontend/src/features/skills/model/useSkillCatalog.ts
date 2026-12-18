import { useInfiniteQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { nextFileCursor } from '../../files/model/filePages'
import { matchesName } from '../../files/model/library'
import { useFilePages } from '../../files/model/useFilePages'
import { skillsApi } from '../api/skillsApi'

export const skillsListKey = (user: string) => ['skills', user, 'list'] as const
export const skillInfoKey = (user: string, id: string) => ['skills', user, 'info', id] as const

export function useSkillCatalog(user: string) {
  const [search, setSearch] = useState('')
  const query = useInfiniteQuery({
    queryKey: skillsListKey(user),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => skillsApi.list(pageParam, signal),
    getNextPageParam: nextFileCursor, retry: false,
  })
  const rows = new Map(query.data?.pages.flatMap(page => page.items).map(skill => [skill.skill_id, skill]))
  const load = () => query.fetchNextPage({ cancelRefetch: false })
  const page = useFilePages([...rows.values()].filter(skill => matchesName(skill.name, search)), {
    search: search.trim(), more: query.hasNextPage, busy: query.isFetching, failed: query.isError, load,
  })
  const empty = !search.trim() ? 'У вас пока нет скиллов' : query.hasNextPage ?
    'На просмотренных страницах совпадений нет' : 'Скиллы не найдены'
  return { search, setSearch, query, page, empty, retry: () => query.isFetchNextPageError ? load() : query.refetch() }
}
