import type { PropsWithChildren } from 'react'
import { App as AntApp, ConfigProvider } from 'antd'
import { theme } from '../theme/theme'

export function AppProviders({ children }: PropsWithChildren) {
  return (
    <ConfigProvider theme={theme}>
      <AntApp>{children}</AntApp>
    </ConfigProvider>
  )
}
