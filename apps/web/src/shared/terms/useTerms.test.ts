import { describe, expect, it } from 'vitest'
import { translate, useTerms, type JourneyTemplate } from './useTerms'

describe('useTerms', () => {
  it('reads labels from the default template', () => {
    const { t } = useTerms()
    expect(t('chapter')).toBe('transfer')
    expect(t('chapter', { capitalize: true })).toBe('Transfer')
    expect(t('entryDay')).toBe('P-day')
  })

  it('falls back to generic words for missing terms', () => {
    const tpl = { terms: {} } as unknown as JourneyTemplate
    expect(translate(tpl, 'chapter')).toBe('chapter')
    expect(translate(tpl, 'places', { capitalize: true })).toBe('Places')
  })

  it('switches when a different template is set', () => {
    const { t, setTemplate, template } = useTerms()
    const original = template.value
    setTemplate({ ...original, terms: { ...original.terms, chapter: 'semester' } })
    expect(t('chapter', { capitalize: true })).toBe('Semester')
    setTemplate(original)
  })

  it('labels hallmark types from the template', () => {
    const { hallmarkLabel } = useTerms()
    expect(hallmarkLabel('baptism')).toBe('Baptism')
  })
})
