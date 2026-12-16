import { afterEach, expect, test } from 'vitest'
import { clearCsrfToken, getCsrfToken, setCsrfToken } from '../../src/api/csrf'

afterEach(clearCsrfToken)

test('replace and clear the token', () => {
  setCsrfToken('first')
  setCsrfToken('second')
  expect(getCsrfToken()).toBe('second')
  clearCsrfToken()
  expect(getCsrfToken()).toBeUndefined()
})

test.each(['', ' ', 'a\nb'])('reject invalid tokens', value => {
  expect(() => setCsrfToken(value)).toThrow(TypeError)
})
