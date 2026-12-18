import { expect, test } from 'vitest'
import { activeCabinet, cabinets, profileReturnPath, sections } from '../../src/app/router/navigation'

test('профиль возвращает только в доступный раздел', () => {
  expect(profileReturnPath('moderator', '/security/incidents')).toBe('/security/incidents')
  expect(profileReturnPath('administrator', '/projects')).toBe('/projects')
  expect(profileReturnPath('administrator', undefined)).toBe('/admin/usage')
  expect(profileReturnPath('user', '/admin/users')).toBe('/chats')
  expect(profileReturnPath('moderator', 'https://example.test')).toBe('/chats')
})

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
  expect(cabinets.moderator.at(1)?.sections.map(section => section.path)).toEqual([path])
  expect(activeCabinet('administrator', path)?.title).toBe('Управление')
})

test.each(['usage', 'users', 'models', 'knowledge', 'chats', 'settings', 'audit', 'dlp/rules'])(
  'прямой переход на /admin/%s доступен только администратору', name => {
    const path = '/admin/' + name
    expect(activeCabinet('user', path)).toBeUndefined()
    expect(activeCabinet('moderator', path)).toBeUndefined()
    expect(activeCabinet('administrator', path)?.home).toBe('/admin/usage')
  },
)

test('административное меню группирует разделы и сохраняет действующие адреса', () => {
  const groups = activeCabinet('administrator', '/admin/usage')?.groups
  expect(groups?.map(group => [group.title, group.sections.map(section => section.path)]))
    .toEqual([
      ['АДМИНИСТРИРОВАНИЕ', ['/admin/usage', '/admin/users', '/admin/models', '/admin/knowledge', '/admin/settings']],
      ['БЕЗОПАСНОСТЬ', ['/security/incidents', '/admin/dlp/rules', '/admin/audit', '/admin/chats']],
    ])
  expect(sections.filter(item => item.path === '/admin/dlp/rules')).toHaveLength(1)
  expect(groups?.[1]?.sections.find(item => item.path === '/admin/chats')?.title).toBe('Журнал чатов')
})
