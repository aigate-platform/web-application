import { createChatsMock } from './chatsMock'
import { createKnowledgeMock } from './knowledgeMock'
import { createSkillsMock } from './skillsMock'
import { createAdminSettingsMock } from './adminSettingsMock'
import { createDlpRulesMock } from './dlpRulesMock'
import { createAdminChatJournalMock } from './adminChatJournalMock'
import { getMockIncident, getMockIncidentFilterOptions, listMockIncidents, mockIncidentMaterial } from './incidentsMock'
import type { Session } from '../../features/auth/api/authApi'

type Account = Session['account']
const accounts: Record<string, Account['role']> = {
  demo_user: 'user', demo_admin: 'administrator', demo_primary: 'administrator', demo_mod: 'moderator',
  demo_first: 'user', demo_blocked: 'user',
}

function mockAccount(login: string, role: Account['role'], mustChangePassword: boolean): Account {
  return {
    login, role, user_id: login, display_name: {
      user: 'Анна Орлова', administrator: 'Дмитрий Соколов', moderator: 'Мария Белова',
    }[role],
    is_primary_admin: login === 'demo_primary', status: login === 'demo_blocked' ? 'blocked' : 'active',
    blocked_at: login === 'demo_blocked' ? '2026-01-02T00:00:00Z' : null,
    created_at: '2026-01-01T00:00:00Z', must_change_password: mustChangePassword,
  }
}

export function createMock() {
  let session: Session | undefined
  const skills = createSkillsMock()
  const settings = createAdminSettingsMock()
  const dlpRules = createDlpRulesMock()
  const chats = createChatsMock(skills.owns, settings.clientSettings)
  const knowledge = createKnowledgeMock(settings.clientSettings)
  let first = true
  const adminChatJournal = createAdminChatJournalMock(() =>
    Object.entries(accounts).map(([login, role]) => mockAccount(login, role, first && login === 'demo_first')))
  const passwords = new Map([['demo_first', 'First-Access-2026-01']])
  const passwordFor = (login: string) => passwords.get(login) ?? 'Demo-Access-2026'
  const error = (status: number, code: string) =>
    Response.json({ code, message: 'Синтетический ответ', trace_id: 'mock' }, { status })
  function issue(account: Account) {
    session = {
      account, csrf_token: crypto.randomUUID(),
      expires_at: new Date(Date.now() + 604800000).toISOString(),
    }
    return Response.json(session)
  }

  return async (url: URL, init: RequestInit) => {
    init.signal?.throwIfAborted()
    const route = init.method + ' ' + url.pathname
    const body = typeof init.body === 'string' ? JSON.parse(init.body) : {}
    if (route === 'POST /api/v1/auth/login') {
      const login = body.login
      const role = accounts[login]
      if (!role || !Object.hasOwn(accounts, login) ||
          body.password !== passwordFor(login)) {
        return error(401, 'INVALID_CREDENTIALS')
      }
      if (login === 'demo_blocked') return error(403, 'FORBIDDEN')
      return issue(mockAccount(login, role, first && login === 'demo_first'))
    }
    const knowledgePath = /^\/api\/v1\/(?:knowledge(?:\/[^/]+(?:\/download)?)?|admin\/knowledge(?:\/[^/]+)?)$/.test(url.pathname)
    const skillsPath = /^\/api\/v1\/skills(?:\/[^/]+)?$/.test(url.pathname)
    const adminSettingsPath = url.pathname === '/api/v1/admin/settings'
    const dlpPath = /^\/api\/v1\/admin\/dlp\/rules(?:\/([^/]+))?$/.exec(url.pathname)
    if (init.method === 'GET' &&
      /^\/api\/v1\/admin\/(?:chats(?:\/[^/]+(?:\/(?:messages|files))?)?|users(?:\/[^/]+)?|files\/[^/]+\/(?:download|preview)|requests\/[^/]+\/context)$/.test(url.pathname)) {
      if (!session || Date.parse(session.expires_at) <= Date.now()) return error(401, 'AUTH_REQUIRED')
      if (session.account.must_change_password) return error(403, 'PASSWORD_CHANGE_REQUIRED')
      if (session.account.role !== 'administrator') return error(403, 'FORBIDDEN')
      return adminChatJournal(url)
    }
    const incidentPath = /^\/api\/v1\/security\/incidents(?:\/([^/]+)(?:\/(chat|messages|context|files)(?:\/([^/]+)\/(download|preview))?)?)?$/.exec(url.pathname)
    if (init.method === 'GET' && incidentPath) {
      if (!session || Date.parse(session.expires_at) <= Date.now()) return error(401, 'AUTH_REQUIRED')
      if (session.account.must_change_password) return error(403, 'PASSWORD_CHANGE_REQUIRED')
      if (session.account.role === 'user') return error(403, 'FORBIDDEN')
      if (url.pathname === '/api/v1/security/incidents/filter-options') return getMockIncidentFilterOptions()
      const [, id, operation, file, action] = incidentPath
      if (!id) return listMockIncidents(url)
      return operation ? mockIncidentMaterial(decodeURIComponent(id), operation, url.searchParams, file && decodeURIComponent(file), action)
        : getMockIncident(decodeURIComponent(id))
    }
    if (adminSettingsPath || dlpPath || knowledgePath || skillsPath || route === 'GET /api/v1/projects' || /^\/api\/v1\/(?:settings\/client|files(?:\/[^/]+(?:\/(?:preview|download))?)?|models|requests\/[^/]+|chats(?:\/[^/]+(?:\/messages)?)?)$/.test(url.pathname)) {
      if (!session || Date.parse(session.expires_at) <= Date.now()) return error(401, 'AUTH_REQUIRED')
      if (session.account.must_change_password) return error(403, 'PASSWORD_CHANGE_REQUIRED')
      if ((adminSettingsPath || dlpPath) && session.account.role !== 'administrator') return error(403, 'FORBIDDEN')
      if (init.method !== 'GET' && new Headers(init.headers).get('X-CSRF-Token') !== session.csrf_token) {
        return error(403, 'CSRF_INVALID')
      }
      if (skillsPath) return skills.handle(session.account.user_id, url, init.method, body)
      if (adminSettingsPath) return settings.handle(init.method, body)
      if (dlpPath) return dlpRules(init.method, dlpPath[1] && decodeURIComponent(dlpPath[1]), body)
      return knowledgePath ? knowledge(url, init, session.account.role === 'administrator') :
        chats(session.account.user_id, url, init)
    }
    if (!['GET /api/v1/auth/me', 'POST /api/v1/auth/logout', 'POST /api/v1/auth/password'].includes(route)) {
      throw new TypeError('Нет локального обработчика')
    }
    if (!session) return error(401, 'AUTH_REQUIRED')
    if (Date.parse(session.expires_at) <= Date.now()) return error(401, 'SESSION_EXPIRED')
    if (route === 'GET /api/v1/auth/me') return Response.json(session)
    if (new Headers(init.headers).get('X-CSRF-Token') !== session.csrf_token) return error(403, 'CSRF_INVALID')
    if (route === 'POST /api/v1/auth/logout') {
      session = undefined
      return new Response(null, { status: 204 })
    }
    if (route === 'POST /api/v1/auth/password') {
      const { login } = session.account
      if (body.current_password !== passwordFor(login)) {
        return error(401, 'INVALID_CREDENTIALS')
      }
      if ([...body.new_password].length < 12) {
        return error(422, 'VALIDATION_ERROR')
      }
      passwords.set(login, body.new_password)
      if (login === 'demo_first') first = false
      return issue({ ...session.account, must_change_password: false })
    }
    throw new TypeError('Нет локального обработчика')
  }
}

export const mockFetch = createMock()
