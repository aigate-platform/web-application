import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { expect, test, vi } from 'vitest'
import type { Session } from '../../src/features/auth/api/authApi'
import type { useAuth } from '../../src/features/auth/model/AuthProvider'
import { sessionInfo } from '../../src/features/auth/model/session'
import { ProfilePage } from '../../src/features/auth/pages/ProfilePage'

const auth = vi.hoisted(() => vi.fn<() => Pick<ReturnType<typeof useAuth>, 'state'>>())
vi.mock('../../src/features/auth/model/AuthProvider', () => ({ useAuth: auth }))

const account: Session['account'] = {
  user_id: 'profile-test',
  role: 'user',
  login: 'test_login',
  display_name: 'Анна Орлова',
  status: 'active',
  created_at: new Date(2026, 0, 15, 12).toISOString(),
  blocked_at: null,
  must_change_password: false,
  is_primary_admin: false,
}

function renderProfile() {
  return renderToStaticMarkup(<MemoryRouter><ProfilePage /></MemoryRouter>)
}

test.each([
  ['active', 'Активен', 'success'],
  ['blocked', 'Заблокирован', 'error'],
  ['deleted', 'Удалён', 'default'],
] as const)('renders the %s status from the account', (status, label, badge) => {
  auth.mockReturnValue({
    state: {
      status: 'authenticated',
      info: { account: { ...account, status }, expires_at: '2099-01-01T00:00:00Z' },
    },
  })

  const html = renderProfile()
  expect(html).toContain(label)
  expect(html).toContain('ant-badge-status-' + badge)
  expect(html).toContain('Анна Орлова')
  expect(html).toContain('>АО<')
  expect(html).toContain('test_login')
  expect(html).toContain('15.01.2026')
  expect(html).toContain('Пользователь')
  expect(html).not.toContain('<input')
})

test.each(['blocked', 'deleted'] as const)('rejects a session for a %s account', status => {
  expect(sessionInfo({
    account: { ...account, status },
    csrf_token: 'mock',
    expires_at: '2099-01-01T00:00:00Z',
  })).toBeNull()
})

test('hides the profile from an anonymous visitor', () => {
  auth.mockReturnValue({ state: { status: 'anonymous', signedOut: false } })
  expect(renderProfile()).toBe('')
})
