import { describe, expect, it } from 'vitest'
import type { SiteChapter, SiteMap } from '@shared/site/types'
import { areaRows, chaptersUpTo, chronological, insideArea, photoPoints } from './mapModel'

const square = (x: number, y: number) =>
  JSON.stringify({ type: 'Polygon', coordinates: [[[x, y], [x + 0.02, y], [x + 0.02, y + 0.02], [x, y + 0.02], [x, y]]] })

function chapter(id: string, number: number, start: string, end: string | null, areaId: string | null, people: string[] = []): SiteChapter {
  return {
    id, kind: 'Transfer', number, name: `Transfer ${number}`, startDate: start, endDate: end,
    people: people.map((name) => ({ name, role: 'Companion' })), areaId, placeName: null,
  }
}

function fixture(): SiteMap {
  const t1 = chapter('t1', 1, '2026-01-05', '2026-02-15', 'north', ['Companion A'])
  const t2 = chapter('t2', 2, '2026-02-16', null, 'south', ['Companion B'])
  return {
    journey: {} as SiteMap['journey'],
    chapters: [t2, t1],
    chapterStats: [],
    areas: [
      { id: 'north', name: 'North', color: '#C2410C', polygonGeoJson: square(10, 10), lat: 10.01, lon: 10.01, chapterIds: ['t1'], counts: [{ chapterId: 't1', photos: 3, videos: 0 }] },
      { id: 'south', name: 'South', color: '#2F5D6B', polygonGeoJson: square(10, 9), lat: 9.01, lon: 10.01, chapterIds: ['t2'], counts: [{ chapterId: 't2', photos: 5, videos: 1 }] },
    ],
    photos: [
      { lat: 10.005, lon: 10.005, chapterId: 't1', photos: 2, videos: 0, cover: {} as SiteMap['photos'][0]['cover'] },
      { lat: 9.005, lon: 10.005, chapterId: 't2', photos: 4, videos: 0, cover: {} as SiteMap['photos'][0]['cover'] },
    ],
    hallmarks: [],
    letters: [
      { key: '3', week: 3, title: 'Week 3', pDayDate: '2026-01-19', chapterId: 't1', areaId: 'north' },
      { key: '8', week: 8, title: 'Week 8', pDayDate: '2026-02-23', chapterId: 't2', areaId: 'south' },
    ],
    route: [],
    city: null,
    overview: null,
    cityLat: null,
    cityLon: null,
  }
}

describe('map model', () => {
  it('orders chapters oldest first and limits by the scrubber', () => {
    const ordered = chronological(fixture().chapters)
    expect(ordered.map((c) => c.id)).toEqual(['t1', 't2'])
    expect([...chaptersUpTo(ordered, 0).ids]).toEqual(['t1'])
    expect(chaptersUpTo(ordered, 0).atEnd).toBe(false)
    expect(chaptersUpTo(ordered, 9).atEnd).toBe(true)
  })

  it('lists areas newest first with companions, counts and the current one', () => {
    const map = fixture()
    const ordered = chronological(map.chapters)
    const rows = areaRows(map, ordered, 1)
    expect(rows.map((r) => r.area.name)).toEqual(['South', 'North'])
    expect(rows[0]).toMatchObject({ companions: ['Companion B'], from: '2026-02-16', to: null, letters: 1, current: true })
    // 5 counted on the area + 4 exact photos that fall inside it.
    expect(rows[0]!.photos).toBe(9)
    expect(rows[1]!.photos).toBe(5)

    // Scrubbed back to transfer 1: only North, and it's the current one.
    expect(areaRows(map, ordered, 0).map((r) => [r.area.name, r.current])).toEqual([['North', true]])
  })

  it('gives exact clusters and hollow area counts, filtered by the scrubber', () => {
    const map = fixture()
    const ordered = chronological(map.chapters)
    const all = photoPoints(map, ordered, 1)
    expect(all.filter((p) => p.exact).map((p) => p.count)).toEqual([2, 4])
    expect(all.filter((p) => !p.exact).map((p) => p.count)).toEqual([3, 6])
    const early = photoPoints(map, ordered, 0)
    expect(early.map((p) => [p.exact, p.count])).toEqual([[true, 2], [false, 3]])
  })

  it('checks whether a point is inside an area', () => {
    const area = fixture().areas[0]!
    expect(insideArea(area, 10.01, 10.01)).toBe(true)
    expect(insideArea(area, 10.03, 10.01)).toBe(false)
  })
})
