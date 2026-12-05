import { describe, expect, it } from 'vitest'
import { onPicture, project } from './project'

describe('map picture projection', () => {
  const b = { west: -10, south: -10, east: 10, north: 10 }

  it('puts the corners and centre where they belong', () => {
    expect(project(b, -10, 10)).toEqual({ x: 0, y: 0 })
    const se = project(b, 10, -10)
    expect(se.x).toBeCloseTo(100)
    expect(se.y).toBeCloseTo(100)
    const c = project(b, 0, 0)
    expect(c.x).toBeCloseTo(50)
    expect(c.y).toBeCloseTo(50)
  })

  it('stretches latitudes the way the map does (Mercator), not evenly', () => {
    const north = { west: 0, south: 50, east: 10, north: 70 }
    // Halfway in degrees (60°N) sits below the middle: the north is stretched.
    expect(project(north, 5, 60).y).toBeGreaterThan(50)
    expect(project(north, 5, 60).y).toBeLessThan(60)
  })

  it('knows what falls off the picture', () => {
    expect(onPicture(project(b, 0, 0))).toBe(true)
    expect(onPicture(project(b, 20, 0))).toBe(false)
    expect(onPicture({ x: 101, y: 50 }, 2)).toBe(true)
  })
})
