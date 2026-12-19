import { renderToStaticMarkup } from 'react-dom/server'
import { expect, test } from 'vitest'
import MarkdownPreview from '../../src/app/components/MarkdownPreview'

test('renders CommonMark and GFM file content with scroll containers for tables and code', () => {
  const markdown = [
    '# Справка', '', '## Раздел', '', '> Цитата', '',
    '1. Первый пункт', '', '- Обычный пункт', '- [x] Готово', '- [ ] Проверить', '',
    '| Имя | Значение |', '| --- | ---: |', '| Версия | 42 |', '',
    '[Документация](https://example.test/guide)', '', '`inline`', '',
    '```text', '<пример>', '```',
  ].join('\n')
  const html = renderToStaticMarkup(<MarkdownPreview source={markdown} />)

  expect(html).toContain('<h1>Справка</h1>')
  expect(html).toContain('<h2>Раздел</h2>')
  expect(html).toContain('<blockquote>')
  expect(html).toContain('<ol>')
  expect(html).toMatch(/<ul[^>]*>/)
  expect(html.match(/<input[^>]*type="checkbox"[^>]*>/g)).toEqual([
    expect.stringContaining('disabled=""'),
    expect.stringContaining('disabled=""'),
  ])
  expect(html).toContain('checked=""')
  expect(html).toContain('<table>')
  expect(html).toContain('aria-label="Таблица"')
  expect(html).toContain('aria-label="Блок кода"')
  expect(html).toContain('href="https://example.test/guide"')
  expect(html).toContain('rel="noopener noreferrer"')
  expect(html).toContain('<code>inline</code>')
  expect(html).toContain('&lt;пример&gt;')
})

test('drops HTML and unsafe link destinations and renders only image descriptions', () => {
  const markdown = [
    '<iframe src="https://external.test/html"></iframe>', '',
    '<script>unsafeMarker()</script>', '',
    '[Сценарий](javascript:unsafeMarker\(\))', '[Данные](data:text/html;base64,PHNjcmlwdD4=)', '',
    '![Описание схемы](https://external.test/picture.png)',
    '![Локальный значок](/api/v1/image.png)',
  ].join('\n')
  const html = renderToStaticMarkup(<MarkdownPreview source={markdown} />)

  expect(html).toContain('Описание схемы')
  expect(html).toContain('Локальный значок')
  expect(html).toContain('<span>Сценарий</span>')
  expect(html).toContain('<span>Данные</span>')
  expect(html).not.toMatch(/<(script|iframe|img|link)\b|\bhref=|\bsrc=|external\.test|unsafeMarker/)
})
