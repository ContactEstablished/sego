import type { HallmarkSaved } from '@shared/api/types'

/** Tells the author when a hallmark's privacy rule changed their photos (e.g. baptism → Family). */
export function privacyNotice(saved: HallmarkSaved): string | null {
  if (saved.mediaMadePrivate === 0 || !saved.madePrivateAs) return null
  const n = saved.mediaMadePrivate
  const who = saved.madePrivateAs === 'Family' ? 'Family-only' : saved.madePrivateAs.toLowerCase()
  return `Saved. ${n === 1 ? '1 photo is' : `${n} photos are`} now ${who}, because ${saved.hallmark.label.toLowerCase()} photos start that way. You can change that in the Inbox.`
}
