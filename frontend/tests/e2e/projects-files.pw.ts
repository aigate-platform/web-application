import { createHash } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
import { expect, test, type Page, type Locator } from '@playwright/test'

const password = 'Demo-Access-2026'
const side = (page: Page) => page.getByRole('complementary', { name: 'Мои чаты' })
const chat = (page: Page) => page.getByRole('region', { name: 'Область чата' })
const files = (page: Page) => page.getByRole('region', { name: 'Файловая библиотека' })
const nav = (page: Page, name: string) => page.getByRole('navigation', { name: 'Основная навигация' }).getByRole('link', { name, exact: true })
const sha = (bytes: Buffer) => createHash('sha256').update(bytes).digest('hex')

async function login(page: Page, user = 'demo_user') {
  await page.goto('/login')
  await page.getByPlaceholder('Введите логин').fill(user)
  await page.getByPlaceholder('Введите пароль', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Войти', exact: true }).click()
  await expect(side(page)).toBeVisible()
}
async function logout(page: Page) {
  await page.getByRole('button', { name: 'Меню пользователя' }).click()
  await page.getByRole('menuitem', { name: 'Выйти' }).click()
  await expect(page).toHaveURL(/\/login$/)
}
async function newChat(page: Page) {
  await side(page).getByRole('button', { name: 'Новый чат' }).click()
  await expect(page).toHaveURL(/\/chats\/[^/]+$/)
  await expect(page.getByRole('heading', { name: 'Новый чат', exact: true })).toBeVisible()
  await expect(side(page).locator('a[aria-current=page]')).toHaveAttribute('href', new URL(page.url()).pathname)
  await expect(chat(page).getByRole('heading', { name: 'Чем могу помочь?' })).toBeVisible()
  await expect(chat(page).getByRole('button', { name: 'Прикрепить файлы' })).toBeEnabled()
  return new URL(page.url()).pathname
}
async function submit(page: Page, text: string) {
  const input = chat(page).getByRole('textbox', { name: 'Сообщение' })
  await input.fill(text)
  await expect(chat(page).getByRole('button', { name: 'Отправить' })).toBeEnabled()
  await chat(page).getByRole('button', { name: 'Отправить' }).click()
}
async function answer(page: Page, input: string) {
  await expect(chat(page).getByText(`Синтетический ответ на сообщение «${input}».`, { exact: true })).toBeVisible({ timeout: 35_000 })
  await expect(chat(page).getByRole('textbox', { name: 'Сообщение' })).toBeEnabled()
}
async function download(page: Page, button: Locator) {
  const [file] = await Promise.all([page.waitForEvent('download'), button.click()])
  return { name: file.suggestedFilename(), bytes: await readFile(await file.path()) }
}
const fixture = (name: string) => fileURLToPath(new URL(`./fixtures/it03/${name}/report.pdf`, import.meta.url))

// IT-02: only the implemented project file library; project CRUD itself is not implemented.
test('IT-02 project file permissions: owner/editor may delete, viewer may read', async ({ page }) => {
  await login(page)
  await nav(page, 'Файлы').click()
  await files(page).getByRole('tab', { name: 'Файлы проектов' }).click()
  for (const [name, canDelete] of [['Редакция.md', true], ['Исследования.md', true], ['Архив.md', false]] as const) {
    const row = files(page).getByRole('row').filter({ hasText: name })
    await expect(row).toBeVisible()
    await expect(row.getByRole('button', { name: 'Открыть ' + name })).toBeVisible()
    await expect(row.getByRole('button', { name: 'Скачать ' + name })).toBeVisible()
    await expect(row.getByRole('button', { name: 'Удалить ' + name })).toHaveCount(canDelete ? 1 : 0)
  }
  const viewer = files(page).getByRole('row').filter({ hasText: 'Архив.md' })
  const original = await download(page, viewer.getByRole('button', { name: 'Скачать Архив.md' }))
  expect(original.name).toBe('Архив.md')
  expect(original.bytes.toString('utf8')).toBe('Материалы проекта')
  await files(page).getByRole('row').filter({ hasText: 'Редакция.md' }).getByRole('button', { name: 'Удалить Редакция.md' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Удалить', exact: true }).click()
  await expect(files(page).getByRole('row').filter({ hasText: 'Редакция.md' })).toHaveCount(0)
  await files(page).getByRole('row').filter({ hasText: 'Исследования.md' }).getByRole('button', { name: 'Удалить Исследования.md' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Удалить', exact: true }).click()
  await expect(files(page).getByRole('row').filter({ hasText: 'Исследования.md' })).toHaveCount(0)
  await expect(viewer).toBeVisible()
})

test('IT-02 local moderator without project membership sees no project files', async ({ page }) => {
  await login(page, 'demo_mod')
  await nav(page, 'Файлы').click()
  await files(page).getByRole('tab', { name: 'Файлы проектов' }).click()
  await expect(files(page).getByText('Нет доступных проектов')).toBeVisible()
  await expect(files(page).getByRole('button', { name: /Скачать/ })).toHaveCount(0)
})

test('IT-03 two genuine same-name PDFs, OCR state, reuse and downloaded originals', async ({ page }) => {
  test.setTimeout(90_000)
  await login(page)
  const path = await newChat(page)
  const originals = await Promise.all([readFile(fixture('a')), readFile(fixture('b'))])
  expect(sha(originals[0]!)).not.toBe(sha(originals[1]!))
  await chat(page).locator('input[type=file]').setInputFiles([fixture('a'), fixture('b')])
  const drafts = chat(page).getByLabel('Вложения черновика')
  await expect(drafts.getByText('Оригинал загружен', { exact: true })).toHaveCount(2)
  // Submission is permitted before OCR, per FR-FILE-008.
  await submit(page, '/slow')
  await expect(chat(page).getByText('Распознавание текста (OCR)', { exact: true }).first()).toBeVisible({ timeout: 10_000 })
  await answer(page, '/slow')
  await expect(chat(page).getByText('Текст готов', { exact: true })).toHaveCount(2)
  const attachments = chat(page).getByRole('button', { name: 'Скачать report.pdf', exact: true })
  await expect(attachments).toHaveCount(2)
  const copies = [await download(page, attachments.nth(0)), await download(page, attachments.nth(1))]
  expect(copies.map(x => x.name)).toEqual(['report.pdf','report.pdf'])
  expect(copies.map(x => sha(x.bytes)).sort()).toEqual(originals.map(sha).sort())
  await chat(page).getByRole('button', { name: 'Прикрепить файлы' }).click()
  await page.getByRole('menuitem', { name: 'Выбрать из библиотеки' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog.getByRole('checkbox', { name: /report\s*\.pdf/ })).toHaveCount(2)
  await dialog.getByRole('checkbox', { name: /report\s*\.pdf/ }).first().check()
  await dialog.getByRole('button', { name: 'Прикрепить', exact: true }).click()
  await expect(drafts.getByText('Текст готов', { exact: true })).toBeVisible()
  await submit(page, 'QA повторное вложение')
  await answer(page, 'QA повторное вложение')
  await nav(page, 'Файлы').click()
  const rows = files(page).getByRole('row').filter({ has: page.getByRole('button', {name: 'Скачать report.pdf', exact: true}) })
  await expect(rows).toHaveCount(2)
  const ids = await rows.evaluateAll(nodes => nodes.map(n => n.getAttribute('data-row-key')))
  expect(ids.every(Boolean)).toBeTruthy()
  expect(new Set(ids).size).toBe(2)
  await nav(page, 'Мои чаты').click()
  await side(page).locator(`a[href="${path}"]`).click()
  await expect(chat(page).getByText('QA повторное вложение', { exact: true })).toBeVisible()
})

test('IT-17 safe TXT and Markdown preview in chat; unchanged originals', async ({ page }) => {
  await login(page)
  await newChat(page)
  const txt = Buffer.from('Кириллица QA\n<script>window.__qaPreview=1</script>\n')
  const md = Buffer.from('# Кириллица QA\n\n<script>window.__qaPreview=1</script>\n\n[ссылка](javascript:window.__qaPreview=2)\n\n<img src=x onerror="window.__qaPreview=3">\n')
  await chat(page).locator('input[type=file]').setInputFiles([
    { name: 'safe.txt', mimeType: 'text/plain', buffer: txt },
    { name: 'safe.md', mimeType: 'text/markdown', buffer: md },
  ])
  const draft = chat(page).getByLabel('Вложения черновика')
  await expect(draft.getByText('Оригинал загружен', { exact: true })).toHaveCount(2)
  await submit(page, 'QA предпросмотр')
  await answer(page, 'QA предпросмотр')
  for (const [name, expected] of [['safe.txt', txt], ['safe.md', md]] as const) {
    await chat(page).getByRole('button', { name: 'Открыть ' + name }).click()
    const modal = page.getByRole('dialog')
    await expect(modal.getByText('Кириллица QA', { exact: false }).first()).toBeVisible()
    await expect(modal.locator('script, [onerror], [href^="javascript:"], textarea, [contenteditable=true]')).toHaveCount(0)
    expect(await page.evaluate(() => (window as Window & {__qaPreview?:number}).__qaPreview)).toBeUndefined()
    const original = await download(page, modal.getByRole('button', { name: 'Скачать оригинал' }))
    expect(original.name).toBe(name)
    expect(sha(original.bytes)).toBe(sha(expected))
    await modal.getByRole('button', { name: 'Закрыть', exact: true }).click()
  }
})

async function createSkill(page: Page, name: string, instruction: string) {
  await page.getByRole('button', { name: 'Создать скилл' }).click()
  const d = page.getByRole('dialog')
  await d.getByLabel('Название').fill(name)
  await d.getByLabel('Текстовая инструкция').fill(instruction)
  await d.getByRole('button', { name: 'Сохранить' }).click()
  await expect(d).toBeHidden()
}

test('IT-28 personal skills CRUD, multiple selection, preserved chat and other account', async ({ page }) => {
  test.setTimeout(90_000)
  await login(page)
  await nav(page, 'Скиллы').click()
  await createSkill(page, 'QA скилл A', 'Сформулируй кратко.')
  await createSkill(page, 'QA скилл B', 'Используй список.')
  const skills = page.getByRole('region', { name: 'Личные скиллы' })
  await skills.getByRole('button', { name: 'Открыть скилл QA скилл A' }).click()
  await expect(page.getByRole('dialog').getByLabel('Текстовая инструкция')).toHaveValue('Сформулируй кратко.')
  await page.getByRole('dialog').getByLabel('Текстовая инструкция').fill('Отвечай кратко и ясно.')
  await page.getByRole('dialog').getByRole('button', { name: 'Сохранить' }).click()
  await expect(page.getByRole('dialog')).toBeHidden()
  await nav(page, 'Мои чаты').click()
  const path = await newChat(page)
  await chat(page).getByRole('button', { name: 'Скиллы' }).click()
  const picker = page.getByRole('dialog')
  await picker.getByRole('checkbox', { name: 'QA скилл B' }).check()
  await picker.getByRole('checkbox', { name: 'QA скилл A' }).check()
  await picker.getByRole('button', { name: 'Применить' }).click()
  const selected = chat(page).getByLabel('Выбранные скиллы')
  await expect(selected.getByText('QA скилл A', { exact: true })).toBeVisible()
  await expect(selected.getByText('QA скилл B', { exact: true })).toBeVisible()
  await submit(page, 'QA история со скиллами')
  await answer(page, 'QA история со скиллами')
  await nav(page, 'Скиллы').click()
  await skills.getByRole('button', { name: 'Удалить скилл QA скилл A' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Удалить', exact: true }).click()
  await expect(skills.getByText('QA скилл A', { exact: true })).toHaveCount(0)
  await nav(page, 'Мои чаты').click()
  await side(page).locator(`a[href="${path}"]`).click()
  await expect(chat(page).getByText('QA история со скиллами', { exact: true })).toHaveCount(1)
  await expect(chat(page).getByText('Синтетический ответ на сообщение «QA история со скиллами».')).toHaveCount(1)
  await logout(page)
  // Login via the existing SPA so its account-specific mock stores are preserved.
  await page.getByPlaceholder('Введите логин').fill('demo_mod')
  await page.getByPlaceholder('Введите пароль', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Войти', exact: true }).click()
  await expect(side(page)).toBeVisible()
  await nav(page, 'Скиллы').click()
  await expect(skills.getByRole('button', { name: 'Открыть скилл Инструкция 1', exact: true })).toBeVisible()
  await expect(skills.getByText('QA скилл B', { exact: true })).toHaveCount(0)
})
