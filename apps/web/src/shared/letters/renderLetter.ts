import MarkdownIt from 'markdown-it'

/**
 * Renders a letter body (Markdown) to HTML for v-html. Safe by construction:
 * - raw HTML is off, so anything in the text (including pasted email HTML) is shown as text;
 * - images only come from the library (`![caption](media:<id>)`); remote images are dropped,
 *   so a letter never makes a request to the internet;
 * - links open in a new tab without access to this page.
 */
export interface RenderOptions {
  /** URL for a library item, or null when it isn't available (e.g. not in this edition). */
  mediaUrl: (id: string) => string | null
  /** Caption to show when the reference has no text of its own. */
  caption?: (id: string) => string | null
}

const MEDIA = /^media:([0-9a-f]{8}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{12})$/i

const md = new MarkdownIt({ html: false, linkify: true, breaks: true, typographer: true })

export function mediaIdOf(src: string | null | undefined): string | null {
  const m = src ? MEDIA.exec(src) : null
  if (!m) return null
  const hex = m[1]!.replaceAll('-', '').toLowerCase()
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}

export function renderLetter(markdown: string, opts: RenderOptions): string {
  const env = { opts }
  return md.render(markdown ?? '', env)
}

md.renderer.rules.image = (tokens, idx, _options, env) => {
  const opts = (env as { opts: RenderOptions }).opts
  const token = tokens[idx]!
  const id = mediaIdOf(String(token.attrGet('src') ?? ''))
  if (!id) return ''
  const url = opts.mediaUrl(id)
  if (!url) return ''
  const caption = token.content.trim() || opts.caption?.(id) || ''
  const esc = md.utils.escapeHtml
  return (
    `<span class="letter-photo" data-media-id="${esc(id)}">` +
    `<img src="${esc(url)}" alt="${esc(caption)}" loading="lazy" decoding="async">` +
    (caption ? `<span class="letter-caption">${esc(caption)}</span>` : '') +
    `</span>`
  )
}

const defaultLinkOpen = md.renderer.rules.link_open ?? ((tokens, idx, options, _env, self) => self.renderToken(tokens, idx, options))
md.renderer.rules.link_open = (tokens, idx, options, env, self) => {
  tokens[idx]!.attrSet('target', '_blank')
  tokens[idx]!.attrSet('rel', 'noopener noreferrer')
  return defaultLinkOpen(tokens, idx, options, env, self)
}

/** Inserts a photo reference at the cursor, on its own paragraph. Returns the new text and cursor. */
export function insertMediaToken(text: string, cursor: number, id: string, caption = ''): { text: string; cursor: number } {
  const safe = caption.replaceAll('[', '(').replaceAll(']', ')').replace(/\s+/g, ' ').trim()
  const token = `![${safe}](media:${id})`
  const before = text.slice(0, cursor).replace(/[ \t]+$/, '')
  const after = text.slice(cursor).replace(/^[ \t]+/, '')
  const lead = before.length === 0 ? '' : before.endsWith('\n\n') ? '' : before.endsWith('\n') ? '\n' : '\n\n'
  const trail = after.length === 0 ? '' : after.startsWith('\n\n') ? '' : after.startsWith('\n') ? '\n' : '\n\n'
  const next = before + lead + token + trail + after
  return { text: next, cursor: (before + lead + token).length }
}
