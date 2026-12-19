import { renderToStaticMarkup } from 'react-dom/server'
import { expect, test, vi } from 'vitest'
import { DataState } from '../../src/shared/ui/DataState'

test('access errors offer a retry only when the page opts in', () => {
  const retry = vi.fn()
  const denied = renderToStaticMarkup(<DataState kind="denied" retry={retry} />)
  expect(denied).toContain('Раздел недоступен')
  expect(denied).not.toContain('Повторить')
  const recoverable = renderToStaticMarkup(<DataState kind="denied" retry={retry} retryDenied />)
  expect(recoverable).toContain('Раздел недоступен')
  expect(recoverable).toContain('Повторить')
  const error = renderToStaticMarkup(<DataState kind="error" title="Не удалось загрузить правила" retry={retry} />)
  expect(error).toContain('Не удалось загрузить правила')
  expect(error).toContain('Повторить')
})

test('announces empty results as status instead of an error', () => {
  const empty = renderToStaticMarkup(<DataState inline kind="empty" title="Совпадений нет" />)
  expect(empty).toContain('role="status"')
  expect(empty).toContain('Совпадений нет')
  expect(empty).not.toContain('Раздел недоступен')
})
