import { expect, test } from '@playwright/test'
import { copyFileSync, utimesSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const fixture = (name: string) => join(import.meta.dirname, '..', '..', 'api', 'tests', 'Journey.Ingest.Tests', 'Fixtures', name)

test('download the map, draw an area, give it to a transfer, and see a photo without GPS placed there', async ({ page, request }) => {
  const root = join(tmpdir(), `journey-e2e-map-${Date.now()}`)
  const create = await request.post('/api/library/create', {
    data: {
      path: root,
      journey: {
        templateKey: 'mission', personName: 'Test Person', journeyName: 'Test Journey', mainCity: 'Lisbon',
        startDate: '2025-09-01', lengthMonths: 24, chapterLengthWeeks: 6, timeZoneId: 'Europe/Lisbon',
      },
    },
  })
  expect(create.ok()).toBeTruthy()

  // A photo with no GPS (or date in the file), taken during the first transfer by its file time.
  const photo = join(root, 'inbox', 'street.jpg')
  copyFileSync(fixture('sample-nometa.jpg'), photo)
  utimesSync(photo, new Date('2025-09-20T12:00:00Z'), new Date('2025-09-20T12:00:00Z'))
  await expect.poll(async () => (await (await request.get('/api/media')).json()).length, { timeout: 30_000 }).toBe(1)

  // 1. Download the offline map (from the local test extract, not the internet).
  await page.goto('/studio.html#/areas')
  await page.getByLabel('Main city of the mission').fill('Lisbon')
  await page.getByRole('button', { name: 'Lisbon, Portugal', exact: true }).click()
  await page.getByLabel(/Map size/).fill('0') // 10 km across
  await expect(page.getByText(/Download: /)).toBeVisible()
  await page.getByRole('button', { name: 'Download the map' }).click()
  await expect(page.getByRole('button', { name: 'Draw a new area' })).toBeVisible({ timeout: 30_000 })

  // 2. Draw an area: four corners, then the first corner again to close it.
  const map = page.getByRole('region', { name: 'Map of the areas' })
  await expect(map.locator('canvas')).toBeVisible()
  await page.waitForTimeout(500) // let the map settle before clicking on it
  await page.getByRole('button', { name: 'Draw a new area' }).click()
  const box = (await map.boundingBox())!
  const cx = box.x + box.width / 2
  const cy = box.y + box.height / 2
  const corners: [number, number][] = [[cx - 120, cy - 90], [cx + 120, cy - 90], [cx + 120, cy + 90], [cx - 120, cy + 90], [cx - 120, cy - 90]]
  for (const [x, y] of corners) {
    await page.mouse.move(x, y)
    await page.mouse.down()
    await page.mouse.up()
    await page.waitForTimeout(150)
  }
  await page.getByLabel('Name').fill('North side')
  await page.getByRole('button', { name: 'Save area' }).click()
  await expect(page.getByRole('list', { name: 'Areas' }).getByText('North side')).toBeVisible()

  // 3. A transfer spent in that area.
  await page.getByRole('button', { name: 'Add transfer' }).click()
  const form = page.getByRole('form', { name: 'New transfer' })
  await form.getByLabel('Start date').fill('2025-09-01')
  await form.getByLabel('End date').fill('2025-10-12')
  await form.getByLabel('Area on the map').selectOption({ label: 'North side' })
  await form.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('list', { name: 'Transfers' })).toContainText('North side')

  // 4. The Inbox says the photo was placed by area.
  await page.getByRole('link', { name: 'Inbox' }).click()
  await expect(page.getByText(/1 placed by area/)).toBeVisible()
  await page.getByRole('button', { name: /street\.jpg/ }).click()
  await expect(page.getByText('Placed in the area served that day (approximate).')).toBeVisible()

  // 5. The site's Map page shows the area with its photo, on the offline map.
  await page.goto('/index.html#/map')
  const areaButton = page.getByRole('button', { name: /North side/ })
  await expect(areaButton).toBeVisible()
  await expect(areaButton).toContainText('1')
  await expect(page.getByRole('region', { name: /Map of Lisbon/ })).toBeVisible()
  await expect(page.getByText('© OpenStreetMap contributors')).toBeVisible()
  await expect(page.getByText('Homes and the apartment are never pinned.', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Whole mission' }).click()
  await expect(page.getByRole('region', { name: 'Map of the whole mission' })).toBeVisible()
})
