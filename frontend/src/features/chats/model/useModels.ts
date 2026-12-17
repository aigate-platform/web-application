import { useQuery } from '@tanstack/react-query'
import { chatsApi } from '../api/chatsApi'
import { modelsKey } from './chatKeys'

export function useModels(user: string) {
  return useQuery({
    queryKey: modelsKey(user),
    queryFn: ({ signal }) => chatsApi.models(signal),
    staleTime: 30_000,
    retry: false,
  })
}
