import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { createMock } from '../../src/app/dev/authMock'
import { clearCsrfToken, setCsrfToken } from '../../src/api/csrf'
import { skillsApi } from '../../src/features/skills/api/skillsApi'
import { chatsApi } from '../../src/features/chats/api/chatsApi'

let mock: ReturnType<typeof createMock>
async function login(login: string) {
  const response = await mock(new URL('https://ui.test/api/v1/auth/login'), {
    method: 'POST', body: JSON.stringify({ login, password: 'Demo-Access-2026' }),
  })
  expect(response.status).toBe(200)
  setCsrfToken((await response.json()).csrf_token)
}

beforeEach(() => {
  mock = createMock()
  vi.stubGlobal('location', { origin: 'https://ui.test' })
  vi.stubGlobal('fetch', mock)
})
afterEach(() => {
  clearCsrfToken()
  vi.unstubAllGlobals()
})

test.each(['demo_user', 'demo_mod', 'demo_admin'])('%s can use the personal catalog with a cursor', async user => {
  await login(user)
  const page = await skillsApi.list()
  expect(page.items).toHaveLength(10)
  expect(page.items.every(skill => skill.skill_id.startsWith(user + '-'))).toBe(true)
  expect(page.next_cursor).toBeTruthy()
  const end = await skillsApi.list(page.next_cursor)
  expect(end.items).toHaveLength(2)
  expect(end.next_cursor).toBeUndefined()
  expect(new Set([...page.items, ...end.items].map(skill => skill.skill_id)).size).toBe(12)
})

test('CRUD preserves instruction text and validates create and patch', async () => {
  await expect(skillsApi.list()).rejects.toMatchObject({ status: 401 })
  await login('demo_user')
  await expect(skillsApi.create({ name: '', text: 'тест' })).rejects.toMatchObject({ status: 422 })
  const skill = await skillsApi.create({ name: 'Советы', text: '  <b>текст</b>\n', description: 'Синтетическое описание' })
  await expect(skillsApi.info(skill.skill_id)).resolves.toEqual(skill)
  await expect(skillsApi.update(skill.skill_id, {})).rejects.toMatchObject({ status: 422 })
  await expect(skillsApi.update(skill.skill_id, { name: '' })).rejects.toMatchObject({ status: 422 })
  await expect(skillsApi.update(skill.skill_id, { name: 'Новое название' }))
    .resolves.toEqual({ ...skill, name: 'Новое название' })
  await expect(skillsApi.update(skill.skill_id, { text: '' })).resolves.toMatchObject({ text: '' })
  await skillsApi.remove(skill.skill_id)
  await expect(skillsApi.info(skill.skill_id)).rejects.toMatchObject({ status: 404 })
  expect((await skillsApi.list()).items.some(row => row.skill_id === skill.skill_id)).toBe(false)
})

test('other roles cannot read, change, delete or apply a foreign skill; deleted IDs and duplicates are rejected', async () => {
  await login('demo_user')
  const own = await skillsApi.create({ name: 'Личный скилл', text: 'Синтетическая инструкция' })
  for (const caller of ['demo_mod', 'demo_admin']) {
    await login(caller)
    await expect(skillsApi.info(own.skill_id)).rejects.toMatchObject({ status: 404 })
    await expect(skillsApi.update(own.skill_id, { name: 'test' })).rejects.toMatchObject({ status: 404 })
    await expect(skillsApi.remove(own.skill_id)).rejects.toMatchObject({ status: 404 })
    expect((await skillsApi.list()).items).not.toContainEqual(own)
    await expect(chatsApi.send(caller + '-0',
      { text: 'Тест', model: { mode: 'auto' }, file_ids: [], skill_ids: [own.skill_id] }, 'foreign'))
      .rejects.toMatchObject({ status: 422 })
  }
  await login('demo_user')
  setCsrfToken('wrong')
  await expect(skillsApi.update(own.skill_id, { text: 'Не менять' })).rejects.toMatchObject({ status: 403, dto: { code: 'CSRF_INVALID' } })
  await login('demo_user')
  await expect(skillsApi.info(own.skill_id)).resolves.toEqual(own)
  const send = (skill_ids: string[]) => chatsApi.send('demo_user-0',
    { text: 'Тест', model: { mode: 'auto' }, file_ids: [], skill_ids }, crypto.randomUUID())
  await expect(send([own.skill_id, own.skill_id])).rejects.toMatchObject({ status: 422 })
  await skillsApi.remove(own.skill_id)
  await expect(send([own.skill_id])).rejects.toMatchObject({ status: 422 })
})
