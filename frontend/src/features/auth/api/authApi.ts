import { api } from '../../../api/client'
import type { components } from '../../../api/generated/schema'

type Schemas = components['schemas']
export type Login = Schemas['Login']
export type PasswordChange = Schemas['PasswordChange']
export type Session = Schemas['Session']

export const authApi = {
  getMe: (signal: AbortSignal) => api.get('/auth/me', { signal }),
  login: (body: Login) => api.post('/auth/login', { body }),
  changePassword: (body: PasswordChange) => api.post('/auth/password', { body }),
  logout: () => api.post('/auth/logout'),
}
