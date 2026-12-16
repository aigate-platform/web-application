let token: string | undefined

export function setCsrfToken(value: string) {
  if (!value.trim() || /[\r\n]/.test(value)) throw new TypeError('Invalid CSRF token')
  token = value
}

export function getCsrfToken() {
  return token
}

export function clearCsrfToken() {
  token = undefined
}
