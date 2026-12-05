import { addProtocol, setWorkerUrl, type StyleSpecification } from 'maplibre-gl'
// MapLibre finds its worker next to its own file, which isn't where Vite puts it (dev or build):
// point it at the bundled copy instead. Same origin, so it also works offline and from the app.
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?url'
import { Protocol } from 'pmtiles'
import { layers, namedFlavor, type Flavor } from '@protomaps/basemaps'

/** Required by the OpenStreetMap licence (ODbL): shown on every map. */
export const ATTRIBUTION = '© OpenStreetMap contributors'

let registered = false

/**
 * The worker's address. The exported site inlines it (one classic script, decisions/006), as a data:
 * URL; a blob: URL made from it is a same-origin worker in every browser.
 */
function workerHref(): string {
  const href = new URL(workerUrl, document.baseURI).href
  if (!href.startsWith('data:')) return href
  const comma = href.indexOf(',')
  const meta = href.slice(0, comma)
  const payload = href.slice(comma + 1)
  const bytes = meta.includes(';base64')
    ? Uint8Array.from(atob(payload), (c) => c.charCodeAt(0))
    : new TextEncoder().encode(decodeURIComponent(payload))
  return URL.createObjectURL(new Blob([bytes], { type: 'text/javascript' }))
}

/** Lets MapLibre read `pmtiles://` URLs (one offline file, read in pieces with range requests). */
export function registerPmtiles(): void {
  if (registered) return
  setWorkerUrl(workerHref())
  const protocol = new Protocol()
  addProtocol('pmtiles', protocol.tile)
  registered = true
}

function cssVar(name: string, fallback: string): string {
  const v = getComputedStyle(document.documentElement).getPropertyValue(name).trim()
  return v || fallback
}

export function isDarkTheme(): boolean {
  return document.documentElement.dataset.theme === 'starlight'
}

/** The Protomaps flavor, tinted with the theme's map tokens. No POI icons, so no sprite is needed. */
export function themedFlavor(dark = isDarkTheme()): Flavor {
  // Drop POI icons: fewer distractions, and no sprite sheet to ship.
  const { pois: _pois, ...base } = namedFlavor(dark ? 'dark' : 'light')
  const land = cssVar('--map-land', base.earth)
  const road = cssVar('--map-road', base.minor_a)
  const water = cssVar('--map-water', base.water)
  return {
    ...base,
    background: land,
    earth: land,
    minor_a: road,
    minor_b: road,
    minor_service: road,
    other: road,
    water,
  }
}

/** Absolute URL of a file under the web app's map-assets folder (works under any base path). */
export function assetUrl(path: string): string {
  return new URL(`map-assets/${path}`, document.baseURI).href
}

/**
 * A style for one offline map file, or just the land colour when no map has been downloaded
 * (overlays such as areas and the route still draw on top).
 */
export function basemapStyle(fileUrl: string | null, opts: { dark?: boolean; lang?: string } = {}): StyleSpecification {
  const flavor = themedFlavor(opts.dark)
  // {fontstack} and {range} must stay literal, so the template is joined by hand.
  const glyphs = `${assetUrl('fonts/')}{fontstack}/{range}.pbf`
  if (!fileUrl) {
    return {
      version: 8,
      glyphs,
      sources: {},
      layers: [{ id: 'background', type: 'background', paint: { 'background-color': flavor.background } }],
    }
  }
  const absolute = new URL(fileUrl, document.baseURI).href
  return {
    version: 8,
    glyphs,
    sources: {
      protomaps: { type: 'vector', url: `pmtiles://${absolute}`, attribution: ATTRIBUTION },
    },
    // Road-number shields need a sprite sheet we don't ship; keep their text, drop the icon.
    layers: layers('protomaps', flavor, { lang: opts.lang ?? navigator.language.split('-')[0] ?? 'en' }).map((l) => {
      if (l.type !== 'symbol' || !l.layout || !('icon-image' in l.layout)) return l
      const { 'icon-image': _icon, ...layout } = l.layout
      return { ...l, layout }
    }),
  }
}

export type Bounds = [[number, number], [number, number]]

export function boundsOf(f: { minLon: number; minLat: number; maxLon: number; maxLat: number }): Bounds {
  return [[f.minLon, f.minLat], [f.maxLon, f.maxLat]]
}

/** A palette for areas: mid-tone colours that read on both themes and stay distinct side by side. */
export const AREA_COLORS: readonly { value: string; name: string }[] = [
  { value: '#C2410C', name: 'Rust' },
  { value: '#2F5D6B', name: 'Teal' },
  { value: '#7A5195', name: 'Plum' },
  { value: '#3F7D3A', name: 'Green' },
  { value: '#B7791F', name: 'Ochre' },
  { value: '#1D4E89', name: 'Blue' },
  { value: '#A23B72', name: 'Rose' },
  { value: '#5C5346', name: 'Stone' },
]
