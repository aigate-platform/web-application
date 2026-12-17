import { useRef, useState } from 'react'
import { authMessage } from './authErrors'

export function useSubmission<T>(
  submit: (values: T) => Promise<void>,
  describeError: (error: unknown) => string = authMessage,
) {
  const pending = useRef(false)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState('')
  async function onFinish(values: T) {
    if (pending.current) return
    pending.current = true
    setLoading(true)
    setError('')
    try {
      await submit(values)
    } catch (reason) {
      setError(describeError(reason))
    } finally {
      pending.current = false
      setLoading(false)
    }
  }
  return { loading, error, onFinish }
}
