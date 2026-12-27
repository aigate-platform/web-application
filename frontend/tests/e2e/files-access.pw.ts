import { expect, test } from '@playwright/test'
import type { components } from '../../src/api/generated/schema'

type S = components['schemas']
const user = '10000000-0000-4000-8000-000000000007'
const projectId = '30000000-0000-4000-8000-000000000001'
const fileId = '11000000-0000-4000-8000-000000000001'
const chatId = '20000000-0000-4000-8000-000000000003'
const time = '2026-12-10T09:00:00Z'
const account: S['Account'] = { user_id: user, login: 'qa_viewer', display_name: 'Наблюдатель (тест)', role: 'user',
  is_primary_admin: false, status: 'active', must_change_password: false, created_at: time, blocked_at: null }
const project: S['Project'] = { project_id: projectId, title: 'Тестовый проект', my_role: 'viewer',
  owner_id: '10000000-0000-4000-8000-000000000001', created_at: time }
const file: S['FileInfo'] = { file_id: fileId, filename: 'qa-private.md', size_bytes: 14, media_type: 'text/markdown',
  scope: { kind: 'project', project_id: projectId, chat_id: chatId }, text_status: 'ready', index_status: 'indexed' }
const session = () => ({ account, csrf_token: 'qa-test-csrf', expires_at: new Date(Date.now() + 3600000).toISOString() })
const error = (code: string) => ({ code, message: 'Синтетический отказ', trace_id: 'qa-ux06' })

// Contract responses simulate the permission change. This proves UI cleanup, not real server ACL.
test('IT-02 IT-17 revoked project file is blocked and removed from UI', async ({ page }) => {
  let revoked = false, deniedReads = 0
  const unexpected: string[] = []
  await page.route('**/api/v1/**', async route => {
    const request = route.request(), url = new URL(request.url()), path = url.pathname.slice('/api/v1'.length)
    if (request.method() !== 'GET') { unexpected.push(request.method() + ' ' + path); return route.fulfill({ status: 405 }) }
    if (path === '/auth/me') return route.fulfill({ json: session() })
    if (path === '/chats') return route.fulfill({ json: { items: [] } })
    if (path === '/projects') return route.fulfill({ json: { items: [project] } })
    if (path === '/files') {
      if (!url.searchParams.has('project_id')) return route.fulfill({ json: { items: [] } })
      if (revoked) return route.fulfill({ status: 403, json: error('FORBIDDEN') })
      return route.fulfill({ json: { items: [file] } })
    }
    if (path === `/files/${fileId}/preview`) {
      if (revoked) { deniedReads++; return route.fulfill({ status: 403, json: error('FORBIDDEN') }) }
      return route.fulfill({ contentType: 'text/plain', body: 'QA-CANARY-2026' })
    }
    unexpected.push(path); return route.fulfill({ status: 404, json: error('NOT_FOUND') })
  })
  await page.goto('/files')
  const library = page.getByRole('region', { name: 'Файловая библиотека' })
  await library.getByRole('tab', { name: 'Файлы проектов' }).click()
  await expect(library.getByRole('row').filter({ hasText: file.filename })).toBeVisible()
  await expect(library.getByRole('button', { name: 'Удалить ' + file.filename })).toHaveCount(0)
  revoked = true
  await library.getByRole('button', { name: 'Открыть ' + file.filename }).click()
  await expect.poll(() => deniedReads).toBe(1)
  // Invalidation can unmount the dialog when the entire project vanishes.
  await expect(library.getByText('Раздел недоступен', { exact: true })).toBeVisible()
  await expect(page.getByText('QA-CANARY-2026', { exact: true })).toHaveCount(0)
  await expect(library.getByRole('row').filter({ hasText: file.filename })).toHaveCount(0)
  expect(unexpected).toEqual([])
})

// A stale history reference is deliberately returned to the frontend. The file lookup is denied.
test('IT-17 stale foreign file ID in history does not expose original', async ({ page }) => {
  const foreign = '11000000-0000-4000-8000-000000000099'
  const personalId = '20000000-0000-4000-8000-000000000002'
  const chat: S['Chat'] = { chat_id: personalId, title: 'Личный тестовый чат', project_id: null,
    created_at: time, updated_at: time, active_request_id: null, can_write: true }
  const message: S['Message'] = { message_id: '90000000-0000-4000-8000-000000000001', chat_id: personalId,
    request_id: '60000000-0000-4000-8000-000000000001', role: 'user', text: 'QA старая ссылка', author: {
      user_id: user, display_name: account.display_name, deleted: false }, model_id: null, created_at: time,
    file_ids: [foreign], sources: [], warnings: [] }
  let deniedInfo = 0, contentReads = 0
  const unexpected: string[] = []
  await page.route('**/api/v1/**', async route => {
    const request = route.request(), path = new URL(request.url()).pathname.slice('/api/v1'.length)
    if (request.method() !== 'GET') { unexpected.push(request.method() + ' ' + path); return route.fulfill({ status: 405 }) }
    if (path === '/auth/me') return route.fulfill({ json: session() })
    if (path === '/chats') return route.fulfill({ json: { items: [] } })
    if (path === `/chats/${personalId}`) return route.fulfill({ json: chat })
    if (path === `/chats/${personalId}/messages`) return route.fulfill({ json: { items: [message] } })
    if (path === '/models') return route.fulfill({ json: { auto_available: false, items: [] } })
    if (path === '/settings/client') return route.fulfill({ json: { supported_extensions: ['txt','md','csv','docx','xlsx','pdf','png','jpg','jpeg'], file_limits: { max_attachments: 10, max_file_bytes: 10000000, max_user_bytes: 20000000000 } } })
    if (path === `/files/${foreign}`) { deniedInfo++; return route.fulfill({ status: 404, json: error('NOT_FOUND') }) }
    if (path === `/files/${foreign}/preview` || path === `/files/${foreign}/download`) {
      contentReads++; return route.fulfill({ status: 404, json: error('NOT_FOUND') })
    }
    unexpected.push(path); return route.fulfill({ status: 404, json: error('NOT_FOUND') })
  })
  await page.goto(`/chats/${personalId}`)
  const area = page.getByRole('region', { name: 'Область чата' })
  await expect(area.getByText(message.text, { exact: true })).toBeVisible()
  await expect(area.getByText('Файл недоступен', { exact: true })).toBeVisible()
  await expect(area.getByRole('button', { name: /Скачать|Открыть/ })).toHaveCount(0)
  expect(deniedInfo).toBeGreaterThan(0)
  expect(contentReads).toBe(0)
  expect(unexpected).toEqual([])
})

// IT-28: stale skill selection is denied by contract stub before the message POST.
test('IT-28 unavailable selected skill blocks send until removed', async ({ page }) => {
  const personalId = '20000000-0000-4000-8000-000000000002'
  const room: S['Chat'] = { chat_id: personalId, title: 'Личный тестовый чат', project_id: null,
    created_at: time, updated_at: time, active_request_id: null, can_write: true }
  const skill: S['Skill'] = { skill_id: '12000000-0000-4000-8000-000000000001', name: 'QA потерянный скилл', text: 'Тестовая инструкция' }
  const model: S['PublicModel'] = { model_id: '50000000-0000-4000-8000-000000000001', provider: 'Синтетический', deployment_type: 'local',
    display_name: 'Тестовая модель A', available: true, context_window: 8192, max_input_tokens: 4096, price_rub_per_token: 0 }
  let revoked = false, deniedSkill = 0, posts = 0
  const unexpected: string[] = []
  await page.route('**/api/v1/**', async route => {
    const request = route.request(), path = new URL(request.url()).pathname.slice('/api/v1'.length)
    if (request.method() === 'POST' && path === `/chats/${personalId}/messages`) {
      posts++; return route.fulfill({ status: 422, json: error('VALIDATION_ERROR') })
    }
    if (request.method() !== 'GET') { unexpected.push(request.method() + ' ' + path); return route.fulfill({ status: 405 }) }
    if (path === '/auth/me') return route.fulfill({ json: session() })
    if (path === '/chats') return route.fulfill({ json: { items: [room] } })
    if (path === `/chats/${personalId}`) return route.fulfill({ json: room })
    if (path === `/chats/${personalId}/messages`) return route.fulfill({ json: { items: [] } })
    if (path === '/models') return route.fulfill({ json: { auto_available: true, items: [model] } })
    if (path === '/settings/client') return route.fulfill({ json: { supported_extensions: ['txt','md','csv','docx','xlsx','pdf','png','jpg','jpeg'], file_limits: { max_attachments: 10, max_file_bytes: 10000000, max_user_bytes: 20000000000 } } })
    if (path === '/skills') return route.fulfill({ json: { items: [skill] } })
    if (path === `/skills/${skill.skill_id}`) {
      if (revoked) { deniedSkill++; return route.fulfill({ status: 404, json: error('NOT_FOUND') }) }
      return route.fulfill({ json: skill })
    }
    unexpected.push(path); return route.fulfill({ status: 404, json: error('NOT_FOUND') })
  })
  await page.goto(`/chats/${personalId}`)
  const area = page.getByRole('region', { name: 'Область чата' })
  await expect(area.getByRole('heading', { name: 'Чем могу помочь?' })).toBeVisible()
  await area.getByRole('button', { name: 'Скиллы' }).click()
  const picker = page.getByRole('dialog')
  await picker.getByRole('checkbox', { name: skill.name }).check()
  await picker.getByRole('button', { name: 'Применить' }).click()
  await expect(area.getByLabel('Выбранные скиллы').getByText(skill.name)).toBeVisible()
  revoked = true
  await area.getByRole('textbox', { name: 'Сообщение' }).fill('QA попытка использования недоступного скилла')
  await area.getByRole('button', { name: 'Отправить' }).click()
  await expect.poll(() => deniedSkill).toBeGreaterThan(0)
  await expect(area.getByText('Уберите недоступные скиллы перед отправкой.')).toBeVisible()
  await expect(area.getByRole('button', { name: 'Отправить' })).toBeDisabled()
  expect(posts).toBe(0)
  expect(unexpected).toEqual([])
  await area.getByLabel('Убрать скилл ' + skill.name).click()
  await expect(area.getByRole('button', { name: 'Отправить' })).toBeEnabled()
})
