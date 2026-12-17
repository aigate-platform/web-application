import type { paths } from './generated/schema'

export type Method = 'get' | 'post' | 'put' | 'patch' | 'delete'
export type Path<M extends Method> = {
  [P in keyof paths]: paths[P] extends Record<M, unknown> ? P : never
}[keyof paths]

type Parameter<K extends string, T> = [T] extends [never]
  ? { [Name in K]?: never }
  : {} extends T ? Partial<Record<K, T>> : Record<K, T>

type ParametersOf<O> = O extends { parameters: infer T } ? T : never
type Value<T, K extends string> = K extends keyof T ? NonNullable<T[K]> : never
type Params<T> = Parameter<'path', Value<T, 'path'>> & Parameter<'query', Value<T, 'query'>>
type HeadersOf<T> = T extends { header: infer H }
  ? Exclude<keyof H, 'X-CSRF-Token'> extends never ? never : Omit<H, 'X-CSRF-Token'>
  : never

type Body<O> = O extends { requestBody: { content: infer C } }
  ? C extends { 'application/json': infer B } ? B
    : C extends { 'multipart/form-data': infer B } ? Omit<B, 'file'> & { file: Blob }
    : never
  : never

type Options<O, T = ParametersOf<O>> = Parameter<'params', Params<T>>
  & Parameter<'headers', HeadersOf<T>>
  & (O extends { requestBody: unknown } ? { body: Body<O> } : { body?: never })
  & { signal?: AbortSignal; timeoutMs?: number }

export type Args<M extends Method, P extends Path<M>, O = Options<paths[P][M]>> =
  {} extends O ? [options?: O] : [options: O]

type Payload<R> = R extends { content: infer C }
  ? C extends { 'application/json': infer B } ? B
    : C extends { 'application/octet-stream': unknown } ? Blob
    : C extends { 'text/plain': unknown } ? string : never
  : void

export type Result<M extends Method, P extends Path<M>> =
  paths[P][M] extends { responses: infer R } ? Payload<R[keyof R & (200 | 201 | 202 | 204)]> : never
