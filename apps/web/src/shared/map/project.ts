/**
 * Web Mercator placement on a map picture whose edges are known (the studio captures them with the
 * picture at export time). Returns percent of the picture's width and height.
 */
export interface PictureBounds {
  west: number
  south: number
  east: number
  north: number
}

function mercY(lat: number): number {
  const clamped = Math.max(-85.05, Math.min(85.05, lat))
  return Math.log(Math.tan(Math.PI / 4 + (clamped * Math.PI) / 360))
}

export function project(b: PictureBounds, lon: number, lat: number): { x: number; y: number } {
  return {
    x: ((lon - b.west) / (b.east - b.west)) * 100,
    y: ((mercY(b.north) - mercY(lat)) / (mercY(b.north) - mercY(b.south))) * 100,
  }
}

/** Inside the picture (with a little margin for labels at the edge)? */
export function onPicture(p: { x: number; y: number }, margin = 0): boolean {
  return p.x >= -margin && p.x <= 100 + margin && p.y >= -margin && p.y <= 100 + margin
}
