import { expect, test, type Page } from '@playwright/test'
import { copyFileSync, createReadStream, existsSync, statSync, utimesSync } from 'node:fs'
import { createServer, type Server } from 'node:http'
import type { AddressInfo } from 'node:net'
import { tmpdir } from 'node:os'
import { extname, join, normalize } from 'node:path'
import { pathToFileURL } from 'node:url'

const fixture = (name: string) => join(import.meta.dirname, '..', '..', 'api', 'tests', 'Journey.Ingest.Tests', 'Fixtures', name)
const LISBON = { lat: 38.7167, lon: -9.1333 }
const day = (offset: number) => new Date(Date.now() + offset * 86_400_000).toISOString().slice(0, 10)

/** A tiny static web host that, like real ones, answers range requests (the zoomable map needs them). */
function serve(root: string, honourRanges = true): Promise<{ server: Server; url: string; ranges: string[] }> {
  const types: Record<string, string> = {
    '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.jpg': 'image/jpeg',
    '.pmtiles': 'application/octet-stream', '.pbf': 'application/x-protobuf', '.m4a': 'audio/mp4',
  }
  const ranges: string[] = []
  const server = createServer((req, res) => {
    const path = normalize(join(root, decodeURIComponent(new URL(req.url ?? '/', 'http://x').pathname)))
    if (!path.startsWith(root) || !existsSync(path) || statSync(path).isDirectory()) {
      res.writeHead(404).end()
      return
    }
    const size = statSync(path).size
    const type = types[extname(path)] ?? 'application/octet-stream'
    const m = /bytes=(\d+)-(\d*)/.exec(req.headers.range ?? '')
    if (m && honourRanges) {
      const start = Number(m[1])
      const end = Math.min(m[2] ? Number(m[2]) : size - 1, size - 1)
      ranges.push(req.url ?? '')
      res.writeHead(206, { 'Content-Type': type, 'Content-Range': `bytes ${start}-${end}/${size}`, 'Content-Length': end - start + 1, 'Accept-Ranges': 'bytes' })
      createReadStream(path, { start, end }).pipe(res)
      return
    }
    res.writeHead(200, { 'Content-Type': type, 'Content-Length': size, 'Accept-Ranges': 'bytes' })
    createReadStream(path).pipe(res)
  })
  return new Promise((resolve) => server.listen(0, '127.0.0.1', () =>
    resolve({ server, url: `http://127.0.0.1:${(server.address() as AddressInfo).port}`, ranges })))
}

async function build(page: Page, edition: 'Family' | 'Public', where: RegExp): Promise<string> {
  page.on('console', (m) => { if (m.type() === 'warning' || m.type() === 'error') console.log(`[studio ${m.type()}] ${m.text()}`) })
  await page.goto('/studio.html#/export')
  await page.getByRole('radio', { name: new RegExp(`^${edition} edition`) }).check()
  await page.getByRole('radio', { name: where }).check()
  await page.getByRole('button', { name: `Build the ${edition} edition` }).click()
  // (The page opens showing the last build's result: wait for this one.)
  const ready = page.getByRole('heading', { name: new RegExp(`^Ready: ${edition.toLowerCase()}-`) })
  await expect(ready).toBeVisible({ timeout: 90_000 })
  await expect(page.getByText(/picture of the map couldn’t be made/)).toHaveCount(0)
  return (await ready.textContent())!.replace('Ready: ', '').trim()
}

test('build the site, then open it straight from a folder and from a web host', async ({ page, request }) => {
  test.setTimeout(180_000)
  const root = join(tmpdir(), `journey-e2e-export-${Date.now()}`)
  const create = await request.post('/api/library/create', {
    data: {
      path: root,
      journey: {
        templateKey: 'mission', personName: 'Test Person', journeyName: 'Test Journey', mainCity: 'Lisbon',
        startDate: day(-200), lengthMonths: 24, chapterLengthWeeks: 6, timeZoneId: 'Europe/Lisbon',
      },
    },
  })
  expect(create.ok()).toBeTruthy()
  expect((await request.put('/api/journey/places', { data: { main: { name: 'Lisbon', ...LISBON } } })).ok()).toBeTruthy()

  // A photo (no GPS), the offline map, an area for the transfer it was taken in, and a letter.
  const photo = join(root, 'inbox', 'tram.jpg')
  copyFileSync(fixture('sample-nometa.jpg'), photo)
  const taken = new Date(`${day(-3)}T12:00:00Z`)
  utimesSync(photo, taken, taken)
  await expect.poll(async () => (await (await request.get('/api/media')).json()).length, { timeout: 30_000 }).toBe(1)
  const photoId = (await (await request.get('/api/media')).json())[0].id as string

  expect((await request.post('/api/maps/download', { data: { city: { centerLat: LISBON.lat, centerLon: LISBON.lon, widthKm: 10 }, overview: true } })).ok()).toBeTruthy()
  await expect.poll(async () => (await (await request.get('/api/maps')).json()).job.status, { timeout: 60_000 }).toBe('Succeeded')

  const d = 0.01
  const square = { type: 'Polygon', coordinates: [[[LISBON.lon - d, LISBON.lat - d], [LISBON.lon + d, LISBON.lat - d], [LISBON.lon + d, LISBON.lat + d], [LISBON.lon - d, LISBON.lat + d], [LISBON.lon - d, LISBON.lat - d]]] }
  const area = await (await request.post('/api/areas', { data: { name: 'Riverside', color: '#2F5D6B', polygonGeoJson: JSON.stringify(square) } })).json()
  // A transfer (new libraries have none yet) spent in that area, covering the photo and today.
  const transfer = await request.post('/api/chapters', {
    data: { kind: 'Transfer', number: 1, name: 'Transfer 1', startDate: day(-30), endDate: day(12), areaId: area.id, people: [] },
  })
  expect(transfer.ok(), await transfer.text()).toBeTruthy()

  const letter = await request.post('/api/letters', {
    data: {
      title: 'Rain and trams', pDayDate: day(-2), visibility: 'Public', media: [photoId],
      bodyMarkdown: `Hola familia!\n\nIt rained all week and we rode the old trams.\n\n![The tram](media:${photoId})`,
    },
  })
  expect(letter.ok(), await letter.text()).toBeTruthy()

  // 1. Build for a folder, and open it from disk (file://) as someone would from a USB stick.
  const folderBuild = await build(page, 'Family', /In a folder or on a USB stick/)
  const folder = join(root, 'exports', folderBuild)
  const outside: string[] = []
  page.on('request', (r) => {
    const u = r.url()
    if (!/^(file|data|blob):/.test(u) && !u.startsWith('http://127.0.0.1')) outside.push(u)
  })

  await page.goto(pathToFileURL(join(folder, 'index.html')).href)
  await expect(page.getByRole('heading', { level: 1, name: 'Rain and trams' })).toBeVisible()
  await expect(page.getByText('Hola familia!')).toBeVisible()
  await expect(page.getByText('Right now')).toBeVisible()
  await expect(page.locator('.now .place')).toHaveText('Riverside')
  await expect(page.getByText(/months? in|Just started/).first()).toBeVisible()
  await expect(page.getByRole('region', { name: 'Preview' })).toHaveCount(0) // no studio controls in an export

  await page.getByRole('link', { name: 'Keep reading the letter' }).click()
  await expect(page.getByText('It rained all week')).toBeVisible()
  const inline = page.locator('.letter-body img').first()
  await expect(inline).toBeVisible()
  // Visible (it has a box) can come before the picture has finished loading: wait for its pixels.
  await expect.poll(() => inline.evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth)).toBeGreaterThan(0)

  await page.getByRole('link', { name: 'Map', exact: true }).first().click()
  const picture = page.getByRole('region', { name: 'Map of Lisbon' })
  await expect(picture).toBeVisible()
  await expect(picture.locator('img')).toBeVisible()
  await expect.poll(() => picture.locator('img').evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth)).toBeGreaterThan(0)
  await expect(page.getByRole('button', { name: /Riverside/ })).toContainText('1')
  await expect(picture.getByText('© OpenStreetMap contributors')).toBeVisible()
  await page.getByRole('button', { name: 'Whole mission' }).click()
  await expect(page.getByRole('region', { name: 'Map of the whole mission' }).locator('img')).toBeVisible()

  await page.getByRole('link', { name: 'Timeline' }).first().click()
  await expect(page.getByText('Rain and trams').first()).toBeVisible()
  expect(outside).toEqual([])

  // 2. Build for a website, and open it from a (local) web host: the zoomable map runs.
  const webBuild = await build(page, 'Public', /On a website/)
  const host = await serve(join(root, 'exports', webBuild))
  outside.length = 0 // the studio's own requests while building
  try {
    await page.goto(`${host.url}/index.html#/map`)
    const live = page.getByRole('region', { name: 'Map of Lisbon' })
    await expect(live.locator('canvas')).toBeVisible({ timeout: 30_000 })
    await expect(page.getByText('© OpenStreetMap contributors')).toBeVisible()
    await expect.poll(() => host.ranges.some((u) => u.includes('city.pmtiles')), { timeout: 30_000 }).toBe(true)
    await page.goto(`${host.url}/index.html#/`)
    await expect(page.getByRole('heading', { level: 1, name: 'Rain and trams' })).toBeVisible()
    expect(outside).toEqual([])
  } finally {
    host.server.close()
  }

  // 3. A host that can't serve the map file in pieces: the site falls back to the picture.
  const plain = await serve(join(root, 'exports', webBuild), false)
  try {
    await page.goto(`${plain.url}/index.html#/map`)
    await expect(page.getByRole('region', { name: 'Map of Lisbon' }).locator('img')).toBeVisible({ timeout: 30_000 })
  } finally {
    plain.server.close()
  }
})
