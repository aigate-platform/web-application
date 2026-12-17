import { expect, test } from 'vitest'
import { activeCabinet, cabinets, sections } from '../../src/app/router/navigation'

test('рабочий кабинет доступен всем, у пользователя нет второго кабинета', () => {
  expect(cabinets.user).toHaveLength(1)
  for (const role of ['user', 'moderator', 'administrator'] as const) {
    for (const path of ['/chats', '/projects', '/files', '/skills', '/usage']) {
      expect(activeCabinet(role, path)?.home).toBe('/chats')
    }
  }
})

test('инциденты имеют один маршрут в двух разных кабинетах', () => {
  const path = '/security/incidents'
  expect(sections.filter(item => item.path === path)).toHaveLength(1)
  expect(activeCabinet('user', path)).toBeUndefined()
  expect(activeCabinet('moderator', path)?.title).toBe('Безопасность')
  expect(activeCabinet('administrator', path)?.title).toBe('Управление')
})

test.each(['usage', 'users', 'models', 'knowledge', 'chats', 'settings', 'audit'])(
  'прямой переход на /admin/%s доступен только администратору', name => {
    const path = '/admin/' + name
    expect(activeCabinet('user', path)).toBeUndefined()
    expect(activeCabinet('moderator', path)).toBeUndefined()
    expect(activeCabinet('administrator', path)?.home).toBe('/admin/usage')
  },
)
