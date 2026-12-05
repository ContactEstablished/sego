import { describe, expect, it } from 'vitest'
import type { MediaItem } from '@shared/api/types'
import { applyClick, prune, type SelectionState } from './selection'
import { formatRange, groupByWeek } from './groupByWeek'

const order = ['a', 'b', 'c', 'd', 'e']
const empty: SelectionState = { selected: new Set(), anchor: null }
const ids = (s: SelectionState) => [...s.selected].sort()

describe('selection', () => {
  it('plain click selects only that item, and clicking it again clears', () => {
    let s = applyClick(order, empty, 'b', {})
    s = applyClick(order, s, 'c', {})
    expect(ids(s)).toEqual(['c'])
    s = applyClick(order, s, 'c', {})
    expect(ids(s)).toEqual([])
  })

  it('ctrl/cmd-click toggles', () => {
    let s = applyClick(order, empty, 'a', { toggle: true })
    s = applyClick(order, s, 'c', { toggle: true })
    s = applyClick(order, s, 'a', { toggle: true })
    expect(ids(s)).toEqual(['c'])
  })

  it('shift-click selects a range in either direction from the anchor', () => {
    let s = applyClick(order, empty, 'd', {})
    s = applyClick(order, s, 'b', { shift: true })
    expect(ids(s)).toEqual(['b', 'c', 'd'])
    s = applyClick(order, s, 'e', { shift: true })
    expect(ids(s)).toEqual(['d', 'e'])
  })

  it('shift+ctrl adds a range to what is already selected', () => {
    let s = applyClick(order, empty, 'a', {})
    s = applyClick(order, s, 'd', { toggle: true })
    s = applyClick(order, s, 'e', { shift: true, toggle: true })
    expect(ids(s)).toEqual(['a', 'd', 'e'])
  })

  it('prune drops items that are no longer shown', () => {
    const s = prune(['a', 'c'], { selected: new Set(['a', 'b']), anchor: 'b' })
    expect(ids(s)).toEqual(['a'])
    expect(s.anchor).toBeNull()
  })
})

const item = (id: string, week: number | null): MediaItem => ({
  id, week, kind: 'Photo', mimeType: 'image/jpeg', originalFileName: `${id}.jpg`, width: null, height: null,
  takenAtUtc: null, takenAtLocal: null, lat: null, lon: null, locationSource: 'None', source: 'Inbox',
  caption: null, starred: false, visibility: 'Family', hidden: false, hasPreview: true,
})

describe('groupByWeek', () => {
  it('groups newest week first with undated items last and computes the date range', () => {
    const groups = groupByWeek([item('x', 2), item('y', null), item('z', 9), item('w', 2)], '2025-09-01')
    expect(groups.map((g) => g.key)).toEqual(['w9', 'w2', 'undated'])
    expect(groups[1]!.items.map((i) => i.id)).toEqual(['x', 'w'])
    expect(groups[0]!.from).toBe('2025-10-27')
    expect(groups[0]!.to).toBe('2025-11-02')
    expect(groups[2]!.from).toBeNull()
  })

  it('formats ranges within and across months', () => {
    expect(formatRange('2025-11-03', '2025-11-09', 'en-US')).toBe('Nov 3 – 9')
    expect(formatRange('2025-10-27', '2025-11-02', 'en-US')).toBe('Oct 27 – Nov 2')
  })
})
