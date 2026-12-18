import { isRecord } from '../../api/errors'
import type { Skill, SkillPatch } from '../../features/skills/api/skillsApi'

const error = (status: number, code: string) =>
  Response.json({ code, message: 'Синтетический ответ', trace_id: 'mock-skills' }, { status })

function valid(input: unknown, create: boolean): input is SkillPatch {
  return isRecord(input) && Object.keys(input).length > 0 &&
    Object.keys(input).every(key => ['name', 'text', 'description'].includes(key) && typeof input[key] === 'string') &&
    (input.name === undefined || (typeof input.name === 'string' && input.name.length > 0)) &&
    (!create || (typeof input.name === 'string' && typeof input.text === 'string'))
}

export function createSkillsMock() {
  let position = 0
  const users = new Map<string, Map<string, { skill: Skill, position: number }>>()
  function library(user: string) {
    const saved = users.get(user)
    if (saved) return saved
    const rows = new Map<string, { skill: Skill, position: number }>()
    for (let n = 12; n > 0; n--) {
      const skill = { skill_id: `${user}-skill-${n}`, name: `Инструкция ${n}`,
        text: n === 1 ? 'Отвечай кратко.' : 'Сформулируй ответ по пунктам.' }
      rows.set(skill.skill_id, { skill, position: ++position })
    }
    users.set(user, rows)
    return rows
  }
  return {
    owns: (user: string, id: string) => library(user).has(id),
    handle(user: string, url: URL, method: string | undefined, body: unknown) {
      const rows = library(user)
      const raw = url.pathname.split('/')[4]
      if (!raw && method === 'GET') {
        const cursor = Number(url.searchParams.get('cursor') ?? position + 1)
        const limit = Number(url.searchParams.get('limit') ?? 20)
        if (!Number.isSafeInteger(cursor) || cursor < 1 || !Number.isInteger(limit) || limit < 1 || limit > 100)
          return error(400, 'VALIDATION_ERROR')
        const available = [...rows.values()].reverse().filter(row => row.position < cursor)
        const page = available.slice(0, limit)
        const last = page.at(-1)
        return Response.json({ items: page.map(row => row.skill),
          next_cursor: last && available.length > limit ? String(last.position) : undefined })
      }
      if (!raw && method === 'POST') {
        if (!valid(body, true) || body.name === undefined || body.text === undefined) return error(422, 'VALIDATION_ERROR')
        const skill = { ...body, name: body.name, text: body.text, skill_id: crypto.randomUUID() }
        rows.set(skill.skill_id, { skill, position: ++position })
        return Response.json(skill, { status: 201 })
      }
      if (raw) {
        const id = decodeURIComponent(raw)
        const row = rows.get(id)
        if (!row) return error(404, 'NOT_FOUND')
        if (method === 'GET') return Response.json(row.skill)
        if (method === 'PATCH') {
          if (!valid(body, false)) return error(422, 'VALIDATION_ERROR')
          row.skill = { ...row.skill, ...body }
          return Response.json(row.skill)
        }
        if (method === 'DELETE') {
          rows.delete(id)
          return new Response(null, { status: 204 })
        }
      }
      throw new TypeError('Нет локального обработчика скиллов')
    },
  }
}
