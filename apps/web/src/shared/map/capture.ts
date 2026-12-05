import { Map as MlMap } from 'maplibre-gl'
import { basemapStyle, registerPmtiles, type Bounds } from './basemap'

export interface CapturedMap {
  jpeg: Blob
  west: number
  south: number
  east: number
  north: number
  width: number
  height: number
}

/**
 * Draws one offline map off screen in the current theme and takes a picture of it (JPEG), with the
 * exact edges of what's in the picture. Exported sites show it where the zoomable map can't run
 * (opened from a folder). Overlays aren't in the picture: the site draws them on top.
 */
export async function captureMap(fileUrl: string, bounds: Bounds, size = { width: 1200, height: 800 }, timeoutMs = 30_000): Promise<CapturedMap> {
  registerPmtiles()
  const box = document.createElement('div')
  box.setAttribute('aria-hidden', 'true')
  Object.assign(box.style, { position: 'fixed', left: '-20000px', top: '0', width: `${size.width}px`, height: `${size.height}px` })
  document.body.appendChild(box)
  const pixelRatio = 2
  const map = new MlMap({
    container: box,
    style: basemapStyle(fileUrl),
    bounds,
    fitBoundsOptions: { padding: 24 },
    interactive: false,
    attributionControl: false,
    fadeDuration: 0,
    pixelRatio,
    localIdeographFontFamily: 'sans-serif',
    canvasContextAttributes: { preserveDrawingBuffer: true },
  })
  try {
    await new Promise<void>((resolve, reject) => {
      const timer = setTimeout(() => reject(new Error('The map took too long to draw.')), timeoutMs)
      map.once('load', () => {
        const done = () => {
          clearTimeout(timer)
          resolve()
        }
        map.once('idle', done)
        map.triggerRepaint()
      })
    })
    const b = map.getBounds()
    const canvas = map.getCanvas()
    const jpeg = await new Promise<Blob>((resolve, reject) =>
      canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('No picture.'))), 'image/jpeg', 0.85))
    return { jpeg, west: b.getWest(), south: b.getSouth(), east: b.getEast(), north: b.getNorth(), width: canvas.width, height: canvas.height }
  } finally {
    map.remove()
    box.remove()
  }
}
