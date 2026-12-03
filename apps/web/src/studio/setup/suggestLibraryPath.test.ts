import { describe, expect, it } from 'vitest'
import { suggestLibraryPath } from './suggestLibraryPath'

describe('suggestLibraryPath', () => {
  it('uses Windows separators for Windows parents', () => {
    expect(suggestLibraryPath('C:\\Users\\a\\Documents\\Libraries\\', 'Sam', 'North Mission'))
      .toBe('C:\\Users\\a\\Documents\\Libraries\\Sam - North Mission')
  })

  it('uses slashes on macOS and strips unsafe characters', () => {
    expect(suggestLibraryPath('/Users/a/Documents', 'Sam: "Jr"', 'A/B?')).toBe('/Users/a/Documents/Sam Jr - AB')
  })

  it('falls back to a default name', () => {
    expect(suggestLibraryPath('/x', '  ', '')).toBe('/x/My Journey')
  })
})
