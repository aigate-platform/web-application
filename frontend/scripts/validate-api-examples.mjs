import { readFile } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
import { createConfig, lintFromString, parseYaml } from '@redocly/openapi-core'

const directory = new URL('../../docs/api/', import.meta.url)
const spec = new URL('public-api.yaml', directory)
const contract = parseYaml(await readFile(spec, 'utf8'))
const examples = JSON.parse(await readFile(new URL('public-examples.json', directory), 'utf8'))
const messagePath = '/chats/{id}/messages'
const requestPath = '/requests/{id}'
const targets = {
  login: ['/auth/login', 'post'],
  sendMessage: [messagePath, 'post'],
  accepted: [messagePath, 'post', '202'],
  pollGenerating: [requestPath, 'get', '200'],
  invite: ['/projects/{id}/invitations', 'post'],
  limits: ['/admin/users/{id}/quotas/{model_id}', 'put'],
  error: [messagePath, 'post', '409'],
  pollCompleted: [requestPath, 'get', '200'],
  pollFailed: [requestPath, 'get', '200'],
}

if (Object.keys(examples).sort().join() !== Object.keys(targets).sort().join()) {
  throw new Error('Public API examples and validation targets must have the same keys')
}

for (const [name, [path, method, status]] of Object.entries(targets)) {
  const operation = contract.paths[path]?.[method]
  const body = status ? operation?.responses[status] : operation?.requestBody
  const media = body?.content?.['application/json']
  if (!media?.schema) throw new Error(`No JSON schema for public example ${name}`)
  media.examples = { ...media.examples, [name]: { value: examples[name] } }
}

const config = await createConfig({
  rules: {
    struct: 'error',
    'no-unresolved-refs': 'error',
    'no-invalid-media-type-examples': { severity: 'error', allowAdditionalProperties: true },
  },
})
const problems = await lintFromString({
  source: JSON.stringify(contract),
  absoluteRef: fileURLToPath(spec),
  config,
})
for (const problem of problems) console.error(`${problem.location[0]?.pointer}: ${problem.message}`)
if (problems.some(problem => problem.severity === 'error')) process.exitCode = 1
else console.log(`Validated ${Object.keys(examples).length} public API examples`)
