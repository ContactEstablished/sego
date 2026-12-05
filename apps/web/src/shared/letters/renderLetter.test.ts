import { describe, expect, it } from 'vitest'
import { insertMediaToken, mediaIdOf, renderLetter } from './renderLetter'

const ID = '01938a8e-0000-7000-8000-00000000000a'
const opts = { mediaUrl: (id: string) => (id === ID ? `/api/media/${id}/web` : null), caption: () => 'From the library' }

describe('renderLetter', () => {
  it('shows library photos in place, with their caption', () => {
    const html = renderLetter(`Hola!\n\n![The street](media:${ID})\n\nMore.`, opts)
    expect(html).toContain(`<img src="/api/media/${ID}/web" alt="The street"`)
    expect(html).toContain('<span class="letter-caption">The street</span>')
    expect(html.indexOf('Hola!')).toBeLessThan(html.indexOf('<img'))
  })

  it('falls back to the library caption and drops photos it may not show', () => {
    expect(renderLetter(`![](media:${ID})`, opts)).toContain('From the library')
    expect(renderLetter('![](media:01938a8e-0000-7000-8000-00000000000b)', opts)).not.toContain('<img')
  })

  it('never loads remote images and never passes HTML through', () => {
    const html = renderLetter('![x](https://tracker.example/p.gif)\n\n<script>alert(1)</script> <b>bold</b>', opts)
    expect(html).not.toContain('<img')
    expect(html).not.toContain('<script>')
    expect(html).toContain('&lt;script&gt;')
    expect(html).not.toContain('<b>')
  })

  it('keeps single line breaks and opens links in a new tab', () => {
    const html = renderLetter('Love,\nTest Person\n\n[talk](https://example.org)', opts)
    expect(html).toContain('Love,<br>')
    expect(html).toContain('target="_blank"')
    expect(html).toContain('rel="noopener noreferrer"')
    expect(renderLetter('[x](javascript:alert(1))', opts)).not.toContain('href="javascript')
  })

  it('normalises media ids with or without dashes', () => {
    expect(mediaIdOf(`media:${ID.replaceAll('-', '')}`)).toBe(ID)
    expect(mediaIdOf('https://example.org/a.jpg')).toBeNull()
  })
})

describe('insertMediaToken', () => {
  it('puts the photo on its own paragraph at the cursor', () => {
    const text = 'First line.\nSecond line.'
    const r = insertMediaToken(text, 'First line.'.length, ID, 'A [caption]')
    expect(r.text).toBe(`First line.\n\n![A (caption)](media:${ID})\n\nSecond line.`)
    expect(r.text.slice(0, r.cursor).endsWith(`(media:${ID})`)).toBe(true)
  })

  it('works in an empty letter', () => {
    expect(insertMediaToken('', 0, ID).text).toBe(`![](media:${ID})`)
  })
})
