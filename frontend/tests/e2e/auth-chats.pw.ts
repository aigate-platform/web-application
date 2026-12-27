import { expect, test, type Page } from '@playwright/test'

// Only the documented local mock accounts; never use production credentials.
const password = 'Demo-Access-2026'

async function login(page: Page, user = 'demo_user', pwd = password) {
  await page.goto('/login')
  await page.getByPlaceholder('Введите логин').fill(user)
  await page.getByPlaceholder('Введите пароль', { exact: true }).fill(pwd)
  await page.getByRole('button', { name: 'Войти', exact: true }).click()
}

const sidebar = (page: Page) => page.getByRole('complementary', { name: 'Мои чаты' })
const chat = (page: Page) => page.getByRole('region', { name: 'Область чата' })
const composer = (page: Page) => chat(page).getByRole('textbox', { name: 'Сообщение' })
const send = (page: Page) => chat(page).getByRole('button', { name: 'Отправить' })

async function ready(page: Page) {
  await expect(page).toHaveURL(/\/chats(?:\/[^/]+)?$/)
  await expect(sidebar(page)).toBeVisible()
}
async function newChat(page: Page) {
  await sidebar(page).getByRole('button', { name: 'Новый чат' }).click()
  await expect(page).toHaveURL(/\/chats\/[^/]+$/)
  await expect(page.getByRole('heading', { name: 'Новый чат', exact: true })).toBeVisible()
  await expect(sidebar(page).locator('a[aria-current=page]')).toHaveAttribute('href', new URL(page.url()).pathname)
  await expect(chat(page).getByRole('heading', { name: 'Чем могу помочь?' })).toBeVisible()
  await expect(chat(page).getByRole('button', { name: /^Модель:/ })).toBeEnabled()
  await expect(composer(page)).toBeEnabled()
  return page.url()
}
async function submit(page: Page, text: string) {
  await composer(page).fill(text)
  await expect(send(page)).toBeEnabled()
  await send(page).click()
}

// FR-AUTH-001, FR-AUTH-006–009; UI subset of IT-01.
test('01 unauthenticated route redirects to login; incorrect password rejected', async ({ page }) => {
  await page.goto('/chats')
  await expect(page).toHaveURL(/\/login$/)
  await page.getByPlaceholder('Введите логин').fill('demo_user')
  await page.getByPlaceholder('Введите пароль', { exact: true }).fill('Wrong-password-2026')
  await page.getByRole('button', { name: 'Войти', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('Неверный логин или пароль')
  await expect(page).toHaveURL(/\/login$/)
})

test('02 blocked account cannot enter', async ({ page }) => {
  await login(page, 'demo_blocked')
  await expect(page.getByRole('alert')).toContainText('Доступ запрещён')
  await expect(page).toHaveURL(/\/login$/)
})

test('03 first login requires new password; mismatch rejected; change unlocks cabinet', async ({ page }) => {
  await login(page, 'demo_first', 'First-Access-2026-01')
  await expect(page).toHaveURL(/\/change-password$/)
  await expect(page.getByText('До смены пароля кабинет недоступен.')).toBeVisible()
  await page.getByPlaceholder('Введите текущий пароль').fill('First-Access-2026-01')
  await page.getByPlaceholder('Введите новый пароль', { exact: true }).fill('New-Access-2026-01')
  await page.getByPlaceholder('Введите новый пароль ещё раз').fill('Different-Access-2026')
  await page.getByRole('button', { name: 'Сохранить пароль' }).click()
  await expect(page.getByText('Пароли не совпадают')).toBeVisible()
  await expect(page).toHaveURL(/\/change-password$/)
  await page.getByPlaceholder('Введите новый пароль ещё раз').fill('New-Access-2026-01')
  await page.getByRole('button', { name: 'Сохранить пароль' }).click()
  await ready(page)
})

test('04 sign in, open profile, return and sign out', async ({ page }) => {
  await login(page)
  await ready(page)
  await page.getByRole('button', { name: 'Меню пользователя' }).click()
  await page.getByRole('menuitem', { name: 'Мой профиль' }).click()
  await expect(page).toHaveURL(/\/profile$/)
  await expect(page.getByText('demo_user', { exact: true })).toBeVisible()
  await page.getByRole('link', { name: 'Вернуться в кабинет' }).click()
  await ready(page)
  await page.getByRole('button', { name: 'Меню пользователя' }).click()
  await page.getByRole('menuitem', { name: 'Выйти' }).click()
  await expect(page).toHaveURL(/\/login$/)
  await expect(page.getByRole('heading', { name: 'Вход в ИИ Шлюз' })).toBeVisible()
})

// FR-CHAT-001–004: actual UI operations on personal chats.
test('05 chat list search and seeded history', async ({ page }) => {
  await login(page)
  await ready(page)
  await sidebar(page).getByRole('textbox', { name: 'Поиск чатов' }).fill('Перенос встречи')
  await expect(sidebar(page).getByRole('link', { name: /Итоги спринта.*перенос встречи/i })).toBeVisible()
  await sidebar(page).getByRole('link', { name: /^Перенос встречи Совпало название$/ }).click()
  await expect(page).toHaveURL(/\/chats\/demo_user-0$/)
  await expect(chat(page).locator('article[data-message]').first()).toBeVisible()
  await sidebar(page).getByRole('textbox', { name: 'Поиск чатов' }).fill('qa-no-such-chat-987123')
  await expect(sidebar(page).getByText('Чаты не найдены')).toBeVisible()
})

test('06 new chat, rename, delete and disappear from list', async ({ page }) => {
  await login(page)
  await ready(page)
  await newChat(page)
  await sidebar(page).getByRole('button', { name: 'Действия чата Новый чат' }).click()
  await page.getByRole('menuitem', { name: 'Переименовать' }).click()
  await page.getByRole('dialog').getByRole('textbox', { name: 'Название чата' }).fill('QA проверка чата')
  await page.getByRole('dialog').getByRole('button', { name: 'Сохранить' }).click()
  await expect(sidebar(page).getByRole('link').filter({ hasText: 'QA проверка чата' })).toBeVisible()
  await sidebar(page).getByRole('button', { name: 'Действия чата QA проверка чата' }).click()
  await page.getByRole('menuitem', { name: 'Удалить' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Удалить' }).click()
  await expect(page).toHaveURL(/\/chats$/)
  await expect(sidebar(page).getByRole('link').filter({ hasText: 'QA проверка чата' })).toHaveCount(0)
})

// FR-JOB-001–003, FR-CHAT-007: UI view over the existing mock transport.
test('07 Auto response and actual selected model are shown', async ({ page }) => {
  await login(page)
  await ready(page)
  await newChat(page)
  await expect(chat(page).getByRole('button', { name: 'Модель: Auto' })).toBeVisible()
  await submit(page, 'QA обычный запрос')
  await expect(chat(page).getByText('QA обычный запрос', { exact: true })).toBeVisible()
  const answer = chat(page).locator('article').filter({ hasText: 'Синтетический ответ на сообщение «QA обычный запрос».' })
  await expect(answer).toBeVisible({ timeout: 20_000 })
  await expect(answer.getByText('Модель Б', { exact: true })).toBeVisible()
  await expect(composer(page)).toBeEnabled()
})

test('08 manual selection and unavailable model', async ({ page }) => {
  await login(page)
  await ready(page)
  await newChat(page)
  await chat(page).getByRole('button', { name: 'Модель: Auto' }).click()
  await expect(page.getByRole('menuitem').filter({ hasText: 'Модель В' })).toHaveAttribute('aria-disabled', 'true')
  await page.getByRole('menuitem').filter({ hasText: 'Модель А' }).click()
  await expect(chat(page).getByRole('button', { name: 'Модель: Модель А' })).toBeVisible()
  await submit(page, 'QA ручной выбор')
  const answer = chat(page).locator('article').filter({ hasText: 'Синтетический ответ на сообщение «QA ручной выбор».' })
  await expect(answer).toBeVisible({ timeout: 20_000 })
  await expect(answer.getByText('Модель А', { exact: true })).toBeVisible()
})

test('09 background request locks current chat but allows another chat', async ({ page }) => {
  await login(page)
  await ready(page)
  const firstUrl = await newChat(page)
  await submit(page, '/slow')
  await expect(composer(page)).toBeDisabled()
  await expect(send(page)).toBeDisabled()
  await expect(sidebar(page).getByLabel('Активный запрос').first()).toBeVisible()
  await sidebar(page).getByRole('link').filter({ hasText: 'Перенос встречи' }).click()
  await expect(page).toHaveURL(/\/demo_user-0$/)
  await expect(composer(page)).toBeEnabled()
  await submit(page, 'QA параллельный чат')
  await expect(chat(page).getByText('Синтетический ответ на сообщение «QA параллельный чат».')).toBeVisible({ timeout: 20_000 })
  // Use client-side navigation. The current mock lives in memory and reload is not a real persistence test.
  const originalId = new URL(firstUrl).pathname.split('/').pop()!
  await sidebar(page).locator(`a[href="/chats/${originalId}"]`).click()
  await expect(page).toHaveURL(firstUrl)
  await expect(chat(page).getByText('/slow', { exact: true })).toHaveCount(1)
  await expect(chat(page).getByText('Синтетический ответ на сообщение «/slow».')).toHaveCount(1, { timeout: 35_000 })
  await expect(composer(page)).toBeEnabled()
})

test('10 failed generation shows error and allows editing the original request', async ({ page }) => {
  await login(page)
  await ready(page)
  await newChat(page)
  await submit(page, '/provider')
  await expect(chat(page).getByRole('alert')).toContainText('Ошибка провайдера', { timeout: 20_000 })
  await expect(chat(page).getByText('/provider', { exact: true })).toBeVisible()
  await chat(page).getByRole('button', { name: 'Изменить запрос', exact: true }).click()
  await expect(composer(page)).toHaveValue('/provider')
  await submit(page, 'QA исправленный запрос')
  await expect(chat(page).getByText('Синтетический ответ на сообщение «QA исправленный запрос».')).toBeVisible({ timeout: 20_000 })
})
