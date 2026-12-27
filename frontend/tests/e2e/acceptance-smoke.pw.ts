import { expect, test, type Page } from '@playwright/test'

async function login(page: Page, user: string) {
  await page.goto('/login')
  await page.getByPlaceholder('Введите логин').fill(user)
  await page.getByPlaceholder('Введите пароль', { exact: true }).fill('Demo-Access-2026')
  await page.getByRole('button', { name: 'Войти', exact: true }).click()
  await expect(page.getByRole('complementary', { name: 'Мои чаты' })).toBeVisible()
}
const nav = (page: Page) => page.getByRole('navigation', { name: 'Основная навигация' })
const link = (page: Page, name: string) => nav(page).getByRole('link', { name, exact: true })
async function profile(page: Page, user: string) {
  await page.getByRole('button', { name: 'Меню пользователя' }).click()
  await page.getByRole('menuitem', { name: 'Мой профиль' }).click()
  await expect(page).toHaveURL(/\/profile$/)
  await expect(page.getByText(user, { exact: true })).toBeVisible()
  if (user === 'demo_primary') await expect(page.getByText('Главный администратор', { exact: true })).toBeVisible()
  await page.getByRole('link', { name: 'Вернуться в кабинет' }).click()
}

test('UI-20A employee: workspace, files, skills and profile', async ({ page }) => {
  await login(page, 'demo_user')
  await expect(link(page, 'Мои чаты')).toBeVisible()
  await expect(link(page, 'Инциденты ИБ')).toHaveCount(0)
  await link(page, 'Файлы').click()
  await expect(page.getByRole('region', { name: 'Файловая библиотека' })).toBeVisible()
  await page.getByRole('tab', { name: 'База знаний' }).click()
  await expect(page.getByRole('tab', { name: 'База знаний' })).toHaveAttribute('aria-selected', 'true')
  await link(page, 'Скиллы').click()
  await expect(page.getByRole('region', { name: 'Личные скиллы' })).toBeVisible()
  await profile(page, 'demo_user')
  await expect(page).toHaveURL(/\/skills$/)
})

test('UI-20A moderator: security journal, not administrative menus', async ({ page }) => {
  await login(page, 'demo_mod')
  await page.getByRole('button', { name: /Сменить кабинет/ }).click()
  await page.getByText('Безопасность', { exact: true }).click()
  await expect(page).toHaveURL(/\/security\/incidents$/)
  await expect(link(page, 'Инциденты ИБ')).toBeVisible()
  await expect(link(page, 'Пользователи')).toHaveCount(0)
  await expect(link(page, 'Правила DLP')).toHaveCount(0)
  await expect(page.getByRole('table')).toBeVisible()
})

test('UI-20A administrator: settings, DLP, journal and knowledge navigation', async ({ page }) => {
  await login(page, 'demo_admin')
  await page.getByRole('button', { name: /Сменить кабинет/ }).click()
  await page.getByText('Управление', { exact: true }).click()
  await expect(link(page, 'Настройки')).toBeVisible()
  await link(page, 'Настройки').click()
  await expect(page).toHaveURL(/\/admin\/settings$/)
  await expect(page.getByText('Раздел в разработке', { exact: true })).toHaveCount(0)
  await link(page, 'Правила DLP').click()
  await expect(page).toHaveURL(/\/admin\/dlp\/rules$/)
  await expect(page.getByRole('table')).toBeVisible()
  await link(page, 'Журнал чатов').click()
  await expect(page).toHaveURL(/\/admin\/chats$/)
  await expect(page.getByRole('table')).toBeVisible()
  await link(page, 'База знаний').click()
  await expect(page).toHaveURL(/\/admin\/knowledge$/)
  await expect(page.getByRole('table')).toBeVisible()
})

test('UI-20A primary administrator profile and sign out', async ({ page }) => {
  await login(page, 'demo_primary')
  await profile(page, 'demo_primary')
  await page.getByRole('button', { name: 'Меню пользователя' }).click()
  await page.getByRole('menuitem', { name: 'Выйти' }).click()
  await expect(page.getByRole('heading', { name: 'Вход в ИИ Шлюз' })).toBeVisible()
})
