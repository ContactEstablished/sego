import type { SiteArea, SiteChapter, SiteMap, SiteRoutePoint } from '@shared/site/types'
import type { Bounds } from '@shared/map/basemap'
import type { CountPoint } from '@shared/map/overlays'

/** Chapters oldest first: the scrubber's order. */
export function chronological(chapters: SiteChapter[]): SiteChapter[] {
  return [...chapters].sort((a, b) => a.startDate.localeCompare(b.startDate) || (a.number ?? 0) - (b.number ?? 0))
}

/** Ids of the chapters up to and including the scrubber position. Null-chapter items show only at the end. */
export function chaptersUpTo(ordered: SiteChapter[], index: number): { ids: Set<string>; atEnd: boolean } {
  const i = Math.max(0, Math.min(index, ordered.length - 1))
  return { ids: new Set(ordered.slice(0, i + 1).map((c) => c.id)), atEnd: i >= ordered.length - 1 }
}

function shows(chapterId: string | null, upTo: { ids: Set<string>; atEnd: boolean }): boolean {
  return chapterId === null ? upTo.atEnd : upTo.ids.has(chapterId)
}

export interface AreaRow {
  area: SiteArea
  chapters: SiteChapter[]
  companions: string[]
  from: string | null
  to: string | null
  photos: number
  letters: number
  current: boolean
}

/** Areas served up to the scrubber position, newest first, with who and when. */
export function areaRows(map: SiteMap, ordered: SiteChapter[], index: number): AreaRow[] {
  const upTo = chaptersUpTo(ordered, index)
  const current = ordered[Math.max(0, Math.min(index, ordered.length - 1))]
  const byId = new Map(ordered.map((c) => [c.id, c]))
  const rows = map.areas
    .map((area): AreaRow | null => {
      const chapters = area.chapterIds.filter((id) => upTo.ids.has(id)).map((id) => byId.get(id)).filter((c): c is SiteChapter => !!c)
      if (chapters.length === 0) return null
      const names = [...new Set(chapters.flatMap((c) => c.people.filter((p) => p.role !== 'Leader').map((p) => p.name)))]
      const ends = chapters.map((c) => c.endDate)
      return {
        area,
        chapters,
        companions: names,
        from: chapters.map((c) => c.startDate).sort()[0] ?? null,
        to: ends.includes(null) ? null : ends.sort().at(-1) ?? null,
        photos: area.counts.filter((c) => shows(c.chapterId, upTo)).reduce((n, c) => n + c.photos, 0)
          + map.photos.filter((p) => p.chapterId && chapters.some((c) => c.id === p.chapterId) && insideArea(area, p.lon, p.lat)).reduce((n, p) => n + p.photos, 0),
        letters: map.letters.filter((l) => l.areaId === area.id && shows(l.chapterId, upTo)).length,
        current: !!current && area.chapterIds.includes(current.id),
      }
    })
    .filter((r): r is AreaRow => r !== null)
  return rows.sort((a, b) => (b.from ?? '').localeCompare(a.from ?? ''))
}

/** Photo counts for the map: exact clusters plus each area's approximate count. */
export function photoPoints(map: SiteMap, ordered: SiteChapter[], index: number): CountPoint[] {
  const upTo = chaptersUpTo(ordered, index)
  const exact = new Map<string, CountPoint>()
  for (const p of map.photos) {
    if (!shows(p.chapterId, upTo)) continue
    const key = `${p.lat},${p.lon}`
    const prev = exact.get(key)
    exact.set(key, { lat: p.lat, lon: p.lon, count: (prev?.count ?? 0) + p.photos + p.videos, exact: true, key })
  }
  const approx = map.areas.map((a): CountPoint => ({
    lat: a.lat,
    lon: a.lon,
    count: a.counts.filter((c) => shows(c.chapterId, upTo)).reduce((n, c) => n + c.photos + c.videos, 0),
    exact: false,
    key: `area:${a.id}`,
  }))
  return [...exact.values(), ...approx.filter((p) => p.count > 0)]
}

/** Ray casting on the area's outline; good enough to credit exact photos to the area they fall in. */
export function insideArea(area: SiteArea, lon: number, lat: number): boolean {
  let ring: number[][] = []
  try {
    const g = JSON.parse(area.polygonGeoJson) as { coordinates?: number[][][] }
    ring = g.coordinates?.[0] ?? []
  } catch {
    return false
  }
  let inside = false
  for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
    const [xi, yi] = [ring[i]![0]!, ring[i]![1]!]
    const [xj, yj] = [ring[j]![0]!, ring[j]![1]!]
    if (yi > lat !== yj > lat && lon < ((xj - xi) * (lat - yi)) / (yj - yi) + xi) inside = !inside
  }
  return inside
}

/** The whole-journey view's box: every stop, with room for the name tags that sit to the right of each dot. */
export function tripBounds(route: SiteRoutePoint[]): Bounds | null {
  if (route.length === 0) return null
  const lons = route.map((p) => p.lon)
  const lats = route.map((p) => p.lat)
  const padX = Math.max(1, (Math.max(...lons) - Math.min(...lons)) * 0.12)
  const padY = Math.max(1, (Math.max(...lats) - Math.min(...lats)) * 0.12)
  return [[Math.min(...lons) - padX, Math.min(...lats) - padY], [Math.max(...lons) + padX * 2, Math.max(...lats) + padY]]
}
