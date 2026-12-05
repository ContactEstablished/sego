import type { ProgressState, SiteProgress, SiteStats } from '@shared/site/types'

function dayNumber(iso: string): number {
  return Math.round(Date.parse(`${iso.slice(0, 10)}T00:00:00Z`) / 86_400_000)
}

export interface StripSegment {
  id: string
  name: string
  state: ProgressState
  /** Percent along the whole journey. */
  left: number
  width: number
  starred: number
  other: number
}

export interface StripMark {
  key: string
  title: string
  starred: boolean
  at: number
}

export interface Strip {
  segments: StripSegment[]
  marks: StripMark[]
  /** Where today falls, in percent (clamped to the strip). */
  today: number
  halfway: number | null
}

/** Lays the chapters out along the journey's dates (start → planned end). */
export function strip(p: SiteProgress): Strip {
  const first = p.chapters[0]?.startDate ?? p.startDate
  const start = Math.min(dayNumber(p.startDate), dayNumber(first))
  const lastEnd = p.chapters.map((c) => c.endDate).filter((d): d is string => !!d).sort().at(-1)
  const end = Math.max(start + 1, dayNumber(p.endDate ?? lastEnd ?? p.today) + 1)
  const span = end - start
  const at = (iso: string) => Math.max(0, Math.min(100, ((dayNumber(iso) - start) / span) * 100))

  const segments = p.chapters.map((c, i): StripSegment => {
    const next = p.chapters[i + 1]
    const from = dayNumber(c.startDate)
    const to = c.endDate ? dayNumber(c.endDate) + 1 : next ? dayNumber(next.startDate) : end
    return {
      id: c.planned ? `planned-${i}` : c.id, name: c.name, state: c.state,
      left: ((from - start) / span) * 100,
      width: Math.max(0.5, ((Math.min(to, end) - from) / span) * 100),
      starred: c.starredHallmarks, other: c.otherHallmarks,
    }
  })
  const marks = p.marks.map((m, i): StripMark => ({ key: `${m.date}-${i}`, title: m.title, starred: m.starred, at: at(m.date) }))
  return { segments, marks, today: at(p.today), halfway: p.halfway ? at(p.halfway) : null }
}

/** "4 months in, 20 to go" (or how long until it starts, or that it's done). */
export function progressWords(p: SiteProgress, longDate: (iso: string) => string): string {
  if (p.today < p.startDate) return `Starts ${longDate(p.startDate)}`
  if (p.monthsTotal !== null && p.endDate && p.today > p.endDate) return `All ${p.monthsTotal} months, done`
  if (p.monthsIn === 0) return p.monthsTotal ? `Just started, ${p.monthsTotal} months to go` : 'Just started'
  const months = p.monthsIn === 1 ? '1 month in' : `${p.monthsIn} months in`
  if (p.monthsTotal === null) return months
  const left = Math.max(0, p.monthsTotal - p.monthsIn)
  return `${months}, ${left} to go`
}

/** One plain sentence: "12 letters, 340 photos, 3 areas and 2 companions so far." */
export function statsSentence(s: SiteStats, words: { entry: string; entries: string; place: string; places: string; companion: string; hallmark: string }): string {
  const n = (count: number, one: string, many: string) => `${count.toLocaleString()} ${count === 1 ? one : many}`
  const parts = [
    s.letters ? n(s.letters, words.entry, words.entries) : '',
    s.photos ? n(s.photos, 'photo', 'photos') : '',
    s.areas ? n(s.areas, words.place, words.places) : '',
    s.companions ? n(s.companions, words.companion, `${words.companion}s`) : '',
    s.starredHallmarks ? n(s.starredHallmarks, `starred ${words.hallmark}`, `starred ${words.hallmark}s`) : '',
  ].filter(Boolean)
  if (parts.length === 0) return ''
  const list = parts.length === 1 ? parts[0]! : `${parts.slice(0, -1).join(', ')} and ${parts.at(-1)}`
  return `${list[0]!.toUpperCase()}${list.slice(1)} so far.`
}

/** The time where they are, in the journey's time zone; works offline (the browser knows the zones). */
export function localTime(timeZone: string, now = new Date()): string {
  try {
    return now.toLocaleTimeString(undefined, { hour: 'numeric', minute: '2-digit', timeZone })
  } catch {
    return now.toLocaleTimeString(undefined, { hour: 'numeric', minute: '2-digit' })
  }
}
