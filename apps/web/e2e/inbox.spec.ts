import { expect, test } from '@playwright/test'
import { copyFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const fixture = (name: string) => join(import.meta.dirname, '..', '..', 'api', 'tests', 'Journey.Ingest.Tests', 'Fixtures', name)

test('a photo dropped in the inbox folder appears in the grid and can be starred', async ({ page, request }) => {
  const root = join(tmpdir(), `journey-e2e-inbox-${Date.now()}`)
  const create = await request.post('/api/library/create', {
    data: {
      path: root,
      journey: {
        templateKey: 'mission', personName: 'Test Person', journeyName: 'Test Journey',
        startDate: '2025-09-01', lengthMonths: 24, chapterLengthWeeks: 6, timeZoneId: 'America/Mexico_City',
      },
    },
  })
  expect(create.ok()).toBeTruthy()

  await page.goto('/studio.html#/inbox')
  await expect(page.getByRole('heading', { name: 'Nothing here yet' })).toBeVisible()

  copyFileSync(fixture('sample-gps.jpg'), join(root, 'inbox', 'sample-gps.jpg'))

  // The watcher imports it and the grid refreshes from the progress stream.
  const tile = page.getByRole('button', { name: /sample-gps\.jpg/ })
  await expect(tile).toBeVisible({ timeout: 30_000 })
  await expect(page.getByRole('heading', { name: /^Week 9 · / })).toBeVisible()
  await expect(tile.locator('img')).toHaveJSProperty('complete', true)

  await tile.click()
  await expect(tile).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByRole('heading', { name: '1 selected' })).toBeVisible()

  await page.getByRole('button', { name: 'Star', exact: true }).click()
  await expect(tile).toHaveAccessibleName(/starred/)

  await page.getByRole('radio', { name: 'Public' }).click()
  await expect(page.getByRole('radio', { name: 'Public' })).toHaveAttribute('aria-checked', 'true')

  await page.getByLabel('Caption').fill('First week')
  await page.getByLabel('Caption').blur()

  // Everything persisted.
  await page.reload()
  const again = page.getByRole('button', { name: /sample-gps\.jpg/ })
  await expect(again).toHaveAccessibleName(/starred.*public/)
  await again.click()
  await expect(page.getByLabel('Caption')).toHaveValue('First week')
})
