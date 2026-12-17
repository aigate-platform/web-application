import { useState } from 'react'
import { authMessage } from './authErrors'

export function useSubmission<T>(submit: (values: T) => Promise<void>) {
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState('')
  async function onFinish(values: T) {
    setLoading(true)
    setError('')
    try {
      await submit(values)
    } catch (reason) {
      setError(authMessage(reason))
    } finally {
      setLoading(false)
    }
  }
  return { loading, error, onFinish }
}
