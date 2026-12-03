import { computed, shallowRef } from 'vue'
import defaultTemplate from '@templates/mission.json'

/**
 * Terminology helper. Every user-facing word that depends on the journey type goes through here:
 * t('chapter') -> "transfer", t('chapter', { capitalize: true }) -> "Transfer".
 * The template is data (templates/*.json), never hard-coded in components.
 */
export interface HallmarkType {
  key: string
  label: string
  starredByDefault: boolean
  defaultVisibility?: string
  computed?: boolean
}

export interface JourneyTemplate {
  key: string
  name: string
  personTitles: string[]
  lengthMonthsOptions: number[]
  defaults: { lengthMonths?: number | null; chapterLengthWeeks: number; entryWeekday: string }
  terms: Record<string, string>
  preChapters: { kind: string; name: string }[]
  hallmarkTypes: HallmarkType[]
}

export type TermKey =
  | 'journey' | 'chapter' | 'chapters' | 'place' | 'places' | 'entry' | 'entries'
  | 'entryDay' | 'companion' | 'training' | 'trainingLong' | 'homecoming' | 'hallmark' | 'hallmarks'

// Generic fallbacks used when a template omits a term.
const GENERIC: Record<TermKey, string> = {
  journey: 'journey', chapter: 'chapter', chapters: 'chapters', place: 'place', places: 'places',
  entry: 'journal entry', entries: 'journal entries', entryDay: 'writing day', companion: 'companion',
  training: 'training', trainingLong: 'training', homecoming: 'homecoming', hallmark: 'hallmark', hallmarks: 'hallmarks',
}

const template = shallowRef<JourneyTemplate>(defaultTemplate as JourneyTemplate)

export function setTemplate(next: JourneyTemplate): void {
  template.value = next
}

export function capitalize(s: string): string {
  return s.length === 0 ? s : s[0]!.toLocaleUpperCase() + s.slice(1)
}

export function translate(tpl: JourneyTemplate, key: TermKey, opts?: { capitalize?: boolean }): string {
  const word = tpl.terms[key] ?? GENERIC[key]
  return opts?.capitalize ? capitalize(word) : word
}

export function useTerms() {
  const t = (key: TermKey, opts?: { capitalize?: boolean }) => translate(template.value, key, opts)
  const hallmarkLabel = (typeKey: string) =>
    template.value.hallmarkTypes.find((h) => h.key === typeKey)?.label ?? capitalize(typeKey)
  return { t, hallmarkLabel, template: computed(() => template.value), setTemplate }
}
