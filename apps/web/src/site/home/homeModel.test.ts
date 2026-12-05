import { describe, expect, it } from 'vitest'
import type { SiteProgress } from '@shared/site/types'
import { localTime, progressWords, statsSentence, strip } from './homeModel'

function progress(today: string): SiteProgress {
  return {
    startDate: '2026-01-01', endDate: '2026-04-10', today, halfway: '2026-02-20', monthsIn: 1, monthsTotal: 4,
    chapters: [
      { id: 'mtc', kind: 'Training', number: null, name: 'Training', startDate: '2026-01-01', endDate: '2026-01-10', state: 'Past', starredHallmarks: 0, otherHallmarks: 1, planned: false },
      { id: 't1', kind: 'Transfer', number: 1, name: 'Transfer 1', startDate: '2026-01-11', endDate: '2026-03-01', state: 'Current', starredHallmarks: 1, otherHallmarks: 0, planned: false },
      { id: 't2', kind: 'Transfer', number: 2, name: 'Transfer 2', startDate: '2026-03-02', endDate: null, state: 'Future', starredHallmarks: 0, otherHallmarks: 0, planned: false },
    ],
    marks: [{ date: '2026-01-31', chapterId: 't1', title: 'A baptism', starred: true }],
  }
}

describe('home model', () => {
  it('lays chapters out by date along the journey', () => {
    const s = strip(progress('2026-02-20'))
    expect(s.segments.map((x) => Math.round(x.left))).toEqual([0, 10, 60])
    expect(s.segments.map((x) => Math.round(x.width))).toEqual([10, 50, 40]) // the open one runs to the planned end
    expect(Math.round(s.today)).toBe(50)
    expect(Math.round(s.marks[0]!.at)).toBe(30)
    expect(s.segments[1]!.starred).toBe(1)
  })

  it('says how far along it is in words', () => {
    const fmt = (iso: string) => iso
    expect(progressWords(progress('2026-02-20'), fmt)).toBe('1 month in, 3 to go')
    expect(progressWords({ ...progress('2025-12-01'), monthsIn: 0 }, fmt)).toBe('Starts 2026-01-01')
    expect(progressWords({ ...progress('2026-05-01'), monthsIn: 4 }, fmt)).toBe('All 4 months, done')
    expect(progressWords({ ...progress('2026-01-05'), monthsIn: 0 }, fmt)).toBe('Just started, 4 months to go')
  })

  it('writes the stats as one sentence, leaving out zeros', () => {
    const words = { entry: 'letter', entries: 'letters', place: 'area', places: 'areas', companion: 'companion', hallmark: 'hallmark' }
    expect(statsSentence({ monthsIn: 3, chapters: 2, areas: 2, companions: 1, starredHallmarks: 0, letters: 12, photos: 1340 }, words))
      .toBe(`12 letters, ${(1340).toLocaleString()} photos, 2 areas and 1 companion so far.`)
    expect(statsSentence({ monthsIn: 0, chapters: 0, areas: 0, companions: 0, starredHallmarks: 0, letters: 0, photos: 0 }, words)).toBe('')
  })

  it('shows the time in the journey time zone, and copes with an unknown zone', () => {
    const noonUtc = new Date('2026-06-01T12:00:00Z')
    expect(localTime('UTC', noonUtc)).toBe(noonUtc.toLocaleTimeString(undefined, { hour: 'numeric', minute: '2-digit', timeZone: 'UTC' }))
    expect(localTime('Not/AZone', noonUtc)).toBeTruthy()
  })
})
