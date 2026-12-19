import type { components } from '../../api/generated/schema'

type InvestigationContext = components['schemas']['InvestigationContext']
const statuses = ['not_sent', 'attempted_unknown', 'provider_responded'] as const

export function serviceContextRecords({ requestId, checkPrefix, createdAt, modelId, count, start = 0 }: {
  requestId: string, checkPrefix: string, createdAt: string, modelId: string | null, count: number, start?: number,
}): InvestigationContext[] {
  return Array.from({ length: count }, (_, offset) => {
    const index = start + offset
    const delivery = statuses[index % statuses.length] ?? 'not_sent'
    return {
      request_id: requestId,
      check_id: `demo-check-${checkPrefix}-${index + 1}`,
      created_at: new Date(Date.parse(createdAt) + index * 1000).toISOString(),
      model_id: delivery === 'not_sent' ? null : modelId,
      delivery,
      fragments: [
        { id: 'demo-fragment-2', text: '  Синтетический фрагмент с исходными отступами.\n\n<demo> & текст.  ' },
        { id: `demo-fragment-${'long-identifier-'.repeat(7)}`, text: 'ДлинныйФрагментБезПробелов'.repeat(24) },
      ],
    }
  })
}
