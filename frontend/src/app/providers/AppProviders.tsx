import type { PropsWithChildren } from 'react'
import { App as AntApp, ConfigProvider } from 'antd'
import { theme } from '../theme/theme'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { AuthProvider } from '../../features/auth/model/AuthProvider'

const client = new QueryClient({
  defaultOptions: { queries: { retry: false, refetchOnWindowFocus: false }, mutations: { retry: false } },
})

export function AppProviders({ children }: PropsWithChildren) {
  return (
    <ConfigProvider theme={theme}>
      <AntApp>
        <QueryClientProvider client={client}>
          <AuthProvider>{children}</AuthProvider>
        </QueryClientProvider>
      </AntApp>
    </ConfigProvider>
  )
}
