import { Result } from 'antd'
import { createBrowserRouter, Navigate } from 'react-router'
import { administration, workspace } from './navigation'

const denied = <Result status="403" title="403" subTitle="Раздел недоступен" />

export const router = createBrowserRouter([
  { path: '/', element: <Navigate to="/chats" replace /> },
  {
    // Replace the closed production boundary only when session checks are available.
    ...(import.meta.env.DEV ? { lazy: () => import('../dev/Preview'), hydrateFallbackElement: <span>Загрузка…</span> } : { element: denied }),
    children: [...workspace, ...administration].map(({ path, title }) => ({
      path,
      caseSensitive: true,
      element: import.meta.env.DEV && <section aria-label={title}>Раздел в разработке</section>,
    })),
  },
  { path: '/403', element: denied },
  { path: '*', element: <Result status="404" title="404" subTitle="Страница не найдена" /> },
])
