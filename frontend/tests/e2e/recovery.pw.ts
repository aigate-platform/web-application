import { expect, test } from '@playwright/test'
import type { components } from '../../src/api/generated/schema'

type S = components['schemas']

// Contract response stub lives outside the page, so reload does not reset its state.
// This tests frontend recovery, not real HTTP authorization or server idempotency.
test('11 reload resumes the same request; no second message POST', async ({ page }) => {
  const user = '10000000-0000-4000-8000-000000000001'
  const chatId = '20000000-0000-4000-8000-000000000001'
  const reqId = '60000000-0000-4000-8000-000000000001'
  const modelId = '50000000-0000-4000-8000-000000000001'
  const time = new Date().toISOString()
  const account: S['Account'] = { user_id: user, login: 'qa_user', display_name: 'Тестовый пользователь', role: 'user',
    is_primary_admin: false, status: 'active', must_change_password: false, created_at: time, blocked_at: null }
  const session = { account, csrf_token: 'qa-stub-csrf', expires_at: new Date(Date.now() + 3600000).toISOString() }
  const room: S['Chat'] = { chat_id: chatId, title: 'Тестовый чат', project_id: null, created_at: time, updated_at: time,
    active_request_id: null, can_write: true }
  const prompt: S['Message'] = { message_id: '90000000-0000-4000-8000-000000000001', request_id: reqId, chat_id: chatId,
    text: 'QA восстановление запроса', role: 'user', author: { user_id: user, display_name: account.display_name, deleted: false },
    model_id: null, created_at: time, file_ids: [], sources: [], warnings: [] }
  const answer: S['Message'] = { ...prompt, message_id: '90000000-0000-4000-8000-000000000002',
    text: 'QA сохранённый ответ', role: 'assistant', author: null, model_id: modelId }
  const pending: S['RequestState'] = { request_id: reqId, chat_id: chatId, message_id: prompt.message_id, status: 'generating',
    accepted_at: time, updated_at: time, model_id: modelId, warnings: [] }
  const completed: S['RequestState'] = { ...pending, status: 'completed', answer, usage: { kind: 'actual', input_tokens: 120, output_tokens: 80 } }
  const model: S['PublicModel'] = { model_id: modelId, display_name: 'Тестовая модель A', provider: 'Синтетический', deployment_type: 'local',
    available: true, context_window: 8192, max_input_tokens: 4096, price_rub_per_token: 0 }
  let received = false, finish = false, posts = 0, polls = 0
  const unexpected: string[] = []
  const keys: string[] = []
  await page.route('**/api/v1/**', async route => {
    const request = route.request(), method = request.method(), path = new URL(request.url()).pathname.slice('/api/v1'.length)
    const ok = (json: unknown, status = 200) => route.fulfill({ status, json })
    if (method === 'GET') {
      if (path === '/auth/me') return ok(session)
      if (path === '/chats') return ok({ items: [room] })
      if (path === `/chats/${chatId}`) return ok(room)
      if (path === `/chats/${chatId}/messages`) return ok({ items: !received ? [] : finish ? [prompt, answer] : [prompt] })
      if (path === '/models') return ok({ items: [model], auto_available: true })
      if (path === '/settings/client') return ok({ supported_extensions: ['txt','md','csv','docx','xlsx','pdf','png','jpg','jpeg'],
        file_limits: { max_attachments: 10, max_file_bytes: 10000000, max_user_bytes: 20000000000 } })
      if (path === `/requests/${reqId}`) {
        polls++
        if (finish) room.active_request_id = null
        return ok(finish ? completed : pending)
      }
    }
    if (method === 'POST' && path === `/chats/${chatId}/messages`) {
      posts++
      keys.push(request.headers()['idempotency-key'] ?? '')
      expect(request.headers()['x-csrf-token']).toBe(session.csrf_token)
      expect(request.postDataJSON()).toEqual({ text: prompt.text, model: { mode: 'auto' }, file_ids: [], skill_ids: [] })
      received = true
      room.active_request_id = reqId
      return ok({ ...pending, status: 'queued', model_id: null }, 202)
    }
    unexpected.push(`${method} ${path}`)
    return ok({ code: 'NOT_FOUND', message: 'Unexpected test route', trace_id: 'qa-stub' }, 404)
  })

  await page.goto(`/chats/${chatId}`)
  const input = page.getByRole('textbox', { name: 'Сообщение' })
  const send = page.getByRole('button', { name: 'Отправить' })
  await input.fill(prompt.text)
  await expect(send).toBeEnabled()
  await send.click()
  await expect(input).toBeDisabled()
  await expect.poll(() => polls).toBeGreaterThan(0)
  const before = polls
  await page.reload()
  await expect(page).toHaveURL(new RegExp(`/chats/${chatId}$`))
  await expect(input).toBeDisabled()
  await expect.poll(() => polls).toBeGreaterThan(before)
  await expect(page.getByText(prompt.text, { exact: true })).toHaveCount(1)
  finish = true
  await expect(page.getByText(answer.text, { exact: true })).toHaveCount(1)
  await expect(input).toBeEnabled()
  expect(posts).toBe(1)
  expect(keys[0]).toBeTruthy()
  expect(unexpected).toEqual([])
})
