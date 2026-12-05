import type { ChapterKind, ChapterPersonRole, PersonRole } from '@shared/api/types'
import { capitalize, type JourneyTemplate, translate } from '@shared/terms/useTerms'

/** Labels for enum values, worded by the journey template (never hard-coded mission terms). */
export function chapterKindLabel(tpl: JourneyTemplate, kind: ChapterKind): string {
  const pre = tpl.preChapters.find((p) => p.kind === kind)
  if (pre) return pre.name
  switch (kind) {
    case 'Transfer': return translate(tpl, 'chapter', { capitalize: true })
    case 'Training': return translate(tpl, 'training', { capitalize: true })
    case 'Home': return translate(tpl, 'homecoming', { capitalize: true })
    case 'Call': return 'Beginning'
    default: return 'Other'
  }
}

export function personRoleLabel(tpl: JourneyTemplate, role: PersonRole): string {
  return role === 'Companion' ? translate(tpl, 'companion', { capitalize: true }) : role
}

export function chapterPersonRoleLabel(tpl: JourneyTemplate, role: ChapterPersonRole): string {
  return role === 'Companion' ? capitalize(translate(tpl, 'companion')) : role
}

export const CHAPTER_KINDS: ChapterKind[] = ['Transfer', 'Call', 'Training', 'Home', 'Custom']
export const PERSON_ROLES: PersonRole[] = ['Companion', 'Leader', 'Member', 'Family', 'Other']
export const CHAPTER_PERSON_ROLES: ChapterPersonRole[] = ['Companion', 'Trainer', 'Trainee', 'Leader', 'Other']
