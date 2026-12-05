import type { MediaItem } from '@shared/api/types'

export interface WeekGroup {
  key: string
  /** null for items with no date. */
  week: number | null
  /** ISO dates (journey-local) of the first and last day of the week, when known. */
  from: string | null
  to: string | null
  items: MediaItem[]
}

function addDays(isoDate: string, days: number): string {
  const d = new Date(`${isoDate}T00:00:00Z`)
  d.setUTCDate(d.getUTCDate() + days)
  return d.toISOString().slice(0, 10)
}

/** Groups items by journey week, newest week first, keeping the API's newest-first order inside. */
export function groupByWeek(items: readonly MediaItem[], startDate: string | null): WeekGroup[] {
  const groups = new Map<string, WeekGroup>()
  for (const item of items) {
    const key = item.week === null ? 'undated' : `w${item.week}`
    let group = groups.get(key)
    if (!group) {
      const from = item.week !== null && startDate ? addDays(startDate, (item.week - 1) * 7) : null
      group = { key, week: item.week, from, to: from ? addDays(from, 6) : null, items: [] }
      groups.set(key, group)
    }
    group.items.push(item)
  }

  return [...groups.values()].sort((a, b) => {
    if (a.week === null) return 1
    if (b.week === null) return -1
    return b.week - a.week
  })
}

/** "Nov 1 – 7" or "Oct 30 – Nov 5" in the user's locale. */
export function formatRange(from: string, to: string, locale?: string): string {
  const f = new Date(`${from}T00:00:00Z`)
  const t = new Date(`${to}T00:00:00Z`)
  const month = new Intl.DateTimeFormat(locale, { month: 'short', timeZone: 'UTC' })
  const sameMonth = f.getUTCMonth() === t.getUTCMonth()
  const left = `${month.format(f)} ${f.getUTCDate()}`
  const right = sameMonth ? `${t.getUTCDate()}` : `${month.format(t)} ${t.getUTCDate()}`
  return `${left} – ${right}`
}
