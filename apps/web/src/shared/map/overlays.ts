import type { GeoJSONSource, Map as MlMap } from 'maplibre-gl'
import type { Feature, FeatureCollection, Geometry, Polygon } from 'geojson'

/** Fonts bundled with the app (public/map-assets/fonts). */
export const LABEL_FONT = ['Noto Sans Medium']

function css(name: string, fallback: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || fallback
}

export function parsePolygon(json: string): Polygon | null {
  try {
    const g = JSON.parse(json) as { type?: string; coordinates?: unknown; geometry?: Polygon }
    const geom = g.type === 'Feature' ? g.geometry : (g as Polygon)
    return geom?.type === 'Polygon' && Array.isArray(geom.coordinates) ? geom : null
  } catch {
    return null
  }
}

function collection<G extends Geometry>(features: Feature<G>[]): FeatureCollection<G> {
  return { type: 'FeatureCollection', features }
}

/** Puts data in a GeoJSON source, creating it (and its layers, via `addLayers`) the first time. */
function upsert(map: MlMap, id: string, data: FeatureCollection, addLayers: () => void) {
  const existing = map.getSource(id) as GeoJSONSource | undefined
  if (existing) {
    existing.setData(data)
    return
  }
  map.addSource(id, { type: 'geojson', data })
  addLayers()
}

export interface AreaShape {
  id: string
  name: string
  color: string
  polygonGeoJson: string
  lat: number
  lon: number
  /** Shown under the name (e.g. "T1–2 · 24 photos"). */
  caption?: string
  dim?: boolean
  selected?: boolean
}

/** Area outlines with a light fill and a name label. */
export function setAreas(map: MlMap, areas: AreaShape[]) {
  const shapes = areas
    .map((a) => ({ a, g: parsePolygon(a.polygonGeoJson) }))
    .filter((x): x is { a: AreaShape; g: Polygon } => x.g !== null)
    .map(({ a, g }): Feature<Polygon> => ({
      type: 'Feature',
      id: a.id,
      geometry: g,
      properties: { id: a.id, color: a.color, dim: a.dim ? 1 : 0, selected: a.selected ? 1 : 0 },
    }))
  const labels = areas.map((a): Feature => ({
    type: 'Feature',
    geometry: { type: 'Point', coordinates: [a.lon, a.lat] },
    properties: { id: a.id, label: a.caption ? `${a.name}\n${a.caption}` : a.name, dim: a.dim ? 1 : 0 },
  }))
  upsert(map, 'areas', collection(shapes), () => {
    map.addLayer({
      id: 'areas-fill',
      type: 'fill',
      source: 'areas',
      paint: {
        'fill-color': ['get', 'color'],
        'fill-opacity': ['case', ['==', ['get', 'dim'], 1], 0.06, ['==', ['get', 'selected'], 1], 0.34, 0.2],
      },
    })
    map.addLayer({
      id: 'areas-line',
      type: 'line',
      source: 'areas',
      paint: {
        'line-color': ['get', 'color'],
        'line-width': ['case', ['==', ['get', 'selected'], 1], 3.5, 2],
        'line-opacity': ['case', ['==', ['get', 'dim'], 1], 0.35, 1],
      },
    })
  })
  upsert(map, 'area-labels', collection(labels), () => {
    map.addLayer({
      id: 'area-labels',
      type: 'symbol',
      source: 'area-labels',
      layout: {
        'text-field': ['get', 'label'],
        'text-font': LABEL_FONT,
        'text-size': 13,
        'text-line-height': 1.3,
        'text-allow-overlap': false,
        'text-padding': 4,
        // Above the area's point, where its photo count sits.
        'text-anchor': 'bottom',
        'text-offset': [0, -1.3],
      },
      paint: {
        'text-color': css('--ink', '#2A211C'),
        'text-halo-color': css('--page', '#FAF4EA'),
        'text-halo-width': 1.5,
        'text-opacity': ['case', ['==', ['get', 'dim'], 1], 0.45, 1],
      },
    })
  })
}

export interface CountPoint {
  lat: number
  lon: number
  count: number
  /** Exact GPS (solid) or placed by area (hollow, approximate). */
  exact: boolean
  key: string
}

/** Photo counts: solid circles where the camera recorded the place, hollow ones on areas. */
export function setPhotoCounts(map: MlMap, points: CountPoint[], visible = true) {
  const data = collection(points.filter((p) => p.count > 0).map((p): Feature => ({
    type: 'Feature',
    geometry: { type: 'Point', coordinates: [p.lon, p.lat] },
    properties: { count: p.count, exact: p.exact ? 1 : 0, key: p.key },
  })))
  const accent = css('--accent', '#A4472F')
  upsert(map, 'photos', data, () => {
    map.addLayer({
      id: 'photos-circle',
      type: 'circle',
      source: 'photos',
      paint: {
        'circle-radius': ['interpolate', ['linear'], ['get', 'count'], 1, 11, 20, 16, 200, 24, 1000, 30],
        'circle-color': ['case', ['==', ['get', 'exact'], 1], accent, css('--card', '#FFFDF8')],
        'circle-stroke-color': accent,
        'circle-stroke-width': 2,
        'circle-opacity': 0.95,
      },
    })
    map.addLayer({
      id: 'photos-count',
      type: 'symbol',
      source: 'photos',
      layout: { 'text-field': ['to-string', ['get', 'count']], 'text-font': LABEL_FONT, 'text-size': 12, 'text-allow-overlap': true },
      paint: { 'text-color': ['case', ['==', ['get', 'exact'], 1], css('--on-accent', '#FFFDF8'), css('--ink', '#2A211C')] },
    })
  })
  for (const id of ['photos-circle', 'photos-count']) {
    if (map.getLayer(id)) map.setLayoutProperty(id, 'visibility', visible ? 'visible' : 'none')
  }
}

export interface RouteStop {
  lat: number
  lon: number
  planned: boolean
}

/** The journey's route: solid where it has happened, dashed for the planned way home. */
export function setRoute(map: MlMap, stops: RouteStop[]) {
  const legs: Feature[] = []
  for (let i = 1; i < stops.length; i++) {
    const a = stops[i - 1]!
    const b = stops[i]!
    legs.push({
      type: 'Feature',
      geometry: { type: 'LineString', coordinates: [[a.lon, a.lat], [b.lon, b.lat]] },
      properties: { planned: b.planned ? 1 : 0 },
    })
  }
  const accent = css('--accent', '#A4472F')
  upsert(map, 'route', collection(legs), () => {
    map.addLayer({
      id: 'route-done',
      type: 'line',
      source: 'route',
      filter: ['==', ['get', 'planned'], 0],
      layout: { 'line-cap': 'round' },
      paint: { 'line-color': accent, 'line-width': 3 },
    })
    map.addLayer({
      id: 'route-planned',
      type: 'line',
      source: 'route',
      filter: ['==', ['get', 'planned'], 1],
      paint: { 'line-color': css('--upcoming', '#CDBDA8'), 'line-width': 3, 'line-dasharray': [2, 2] },
    })
  })
}
