import Schema from '@rc-component/async-validator'
import { expect, test } from 'vitest'
import { skillInstructionRule } from '../../src/features/skills/model/skillInstruction'

const schema = new Schema({ text: skillInstructionRule })

test.each([undefined, '', '   ', '\t\n\u00a0'])('rejects a missing or blank instruction (%j)', async text => {
  await expect(schema.validate({ text })).rejects.toMatchObject({
    fields: { text: [{ message: 'Введите текстовую инструкцию' }] },
  })
})

test('accepts a nonempty instruction and preserves its formatting', async () => {
  const text = '  Проверь расчёт.\n'
  await expect(schema.validate({ text })).resolves.toEqual({ text })
})
