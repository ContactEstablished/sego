/** Date words for the follower site, in the reader's locale. Dates are journey-local ISO days. */
function day(iso: string): Date {
  return new Date(`${iso.slice(0, 10)}T00:00:00`)
}

export function longDate(iso: string): string {
  return day(iso).toLocaleDateString(undefined, { weekday: 'long', month: 'short', day: 'numeric', year: 'numeric' })
}

export function shortDate(iso: string): string {
  return day(iso).toLocaleDateString(undefined, { month: 'short', day: 'numeric' })
}

export function weekday(iso: string): string {
  return day(iso).toLocaleDateString(undefined, { weekday: 'long' })
}

export function dateRange(from: string, to: string | null): string {
  const f = day(from)
  const opts: Intl.DateTimeFormatOptions = { month: 'short', day: 'numeric' }
  if (!to) return `${f.toLocaleDateString(undefined, opts)} – now`
  return `${f.toLocaleDateString(undefined, opts)} – ${day(to).toLocaleDateString(undefined, opts)}`
}

export function plural(n: number, one: string, many = `${one}s`): string {
  return `${n} ${n === 1 ? one : many}`
}

/** "14 photos · 1 video · 1 voice note" (only the parts that aren't zero). */
export function mediaCounts(photos: number, videos: number, voice = 0): string {
  return [
    photos ? plural(photos, 'photo') : '',
    videos ? plural(videos, 'video') : '',
    voice ? plural(voice, 'voice note') : '',
  ].filter(Boolean).join(' · ')
}

export function duration(ms: number | null): string {
  if (!ms) return ''
  const s = Math.round(ms / 1000)
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`
}
