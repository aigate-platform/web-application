import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { expect, test } from 'vitest'
import { ComposerRequestErrors } from '../../src/features/chats/components/MessageComposer'

const failed = { isError: true, isFetching: false, refetch: () => undefined }
const recovered = { ...failed, isError: false }
const render = (settings: typeof failed, models: typeof failed) =>
  renderToStaticMarkup(createElement(ComposerRequestErrors, { settings, models }))

test('composer puts both request errors in one alert with separate retry actions', () => {
  const html = render(failed, failed)
  expect(html.match(/role="alert"/g)).toHaveLength(1)
  expect(html).toContain('aria-label="Повторить загрузку ограничений файлов"')
  expect(html).toContain('aria-label="Повторить загрузку моделей"')
})

test('recovering one request removes only its own error and retry', () => {
  expect(render(recovered, failed)).not.toContain('ограничений файлов')
  expect(render(recovered, failed)).toContain('Повторить загрузку моделей')
  expect(render(failed, recovered)).not.toContain('Повторить загрузку моделей')
  expect(render(failed, recovered)).toContain('Повторить загрузку ограничений файлов')
  expect(render(recovered, recovered)).toBe('')
})
