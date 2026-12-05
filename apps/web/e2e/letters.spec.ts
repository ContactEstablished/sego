import { expect, test } from '@playwright/test'
import { copyFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const fixture = (name: string) => join(import.meta.dirname, '..', '..', 'api', 'tests', 'Journey.Ingest.Tests', 'Fixtures', name)

test('write a letter with a photo, make it a baptism, and check both site editions', async ({ page, request }) => {
  const root = join(tmpdir(), `journey-e2e-letters-${Date.now()}`)
  const create = await request.post('/api/library/create', {
    data: {
      path: root,
      journey: {
        templateKey: 'mission', personName: 'Test Person', journeyName: 'Test Journey',
        startDate: '2025-09-01', lengthMonths: 24, chapterLengthWeeks: 6, timeZoneId: 'America/Denver',
      },
    },
  })
  expect(create.ok()).toBeTruthy()

  // A photo from week 9 (2025-11-01 in Denver), shared publicly to begin with.
  copyFileSync(fixture('sample-gps.jpg'), join(root, 'inbox', 'sample-gps.jpg'))
  await expect.poll(async () => (await (await request.get('/api/media')).json()).length, { timeout: 30_000 }).toBe(1)
  const [photo] = await (await request.get('/api/media')).json()
  expect((await request.patch('/api/media', { data: { ids: [photo.id], visibility: 'Public' } })).ok()).toBeTruthy()

  // Write the letter.
  await page.goto('/studio.html#/letters')
  await page.getByRole('button', { name: 'New letter' }).click()
  const editor = page.getByRole('form', { name: 'New letter' })
  await editor.getByLabel('Title', { exact: true }).fill('Rain and tamales')
  await editor.getByLabel('P-day date').fill('2025-11-02')
  await editor.getByLabel('P-day date').dispatchEvent('change')
  await expect(editor.getByLabel('Week', { exact: true })).toHaveValue('9')
  await editor.getByLabel('The letter').fill('Hola familia!\n\nIt rained so hard we taught standing on chairs.')
  await editor.getByRole('radio', { name: 'Public' }).click()

  await editor.getByRole('button', { name: 'Add from library…' }).click()
  const picker = page.getByRole('dialog', { name: 'Add photos from the library' })
  await picker.getByRole('button', { name: 'sample-gps.jpg' }).click()
  await picker.getByRole('button', { name: 'Add 1 item' }).click()
  await expect(editor.getByText('Photos and recordings (1)')).toBeVisible()

  // Put the photo between the two paragraphs.
  const body = editor.getByLabel('The letter')
  await body.focus()
  await body.evaluate((el: HTMLTextAreaElement) => el.setSelectionRange('Hola familia!'.length, 'Hola familia!'.length))
  await editor.getByRole('button', { name: 'Insert photo here' }).click()
  await editor.getByRole('button', { name: 'Insert sample-gps.jpg' }).click()
  await expect(body).toHaveValue(new RegExp(`^Hola familia!\\n\\n!\\[\\]\\(media:${photo.id}\\)\\n\\nIt rained`))

  await editor.getByRole('button', { name: 'Preview' }).click()
  await expect(editor.locator('.letter-body img')).toHaveAttribute('src', `/api/media/${photo.id}/web`)
  await editor.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('status')).toHaveText('Saved.')
  await expect(page.getByRole('navigation', { name: 'Letters' })).toContainText('Rain and tamales')

  // Make the photo a baptism from the Inbox: it becomes Family-only and links to the same week's letter.
  await page.getByRole('link', { name: 'Inbox' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Inbox' })).toBeVisible()
  await page.getByRole('button', { name: /sample-gps\.jpg/ }).click()
  await page.getByRole('button', { name: 'Make a hallmark…' }).click()
  const make = page.getByRole('form', { name: 'Make a hallmark' })
  await make.getByLabel('Kind').selectOption('baptism')
  await make.getByLabel('Title (optional)').fill('A baptism')
  await expect(make.getByLabel('Date')).toHaveValue('2025-11-01')
  await make.getByRole('button', { name: 'Create' }).click()
  await expect(page.getByRole('status')).toContainText('1 photo is now Family-only')
  await expect(page.getByRole('button', { name: /sample-gps\.jpg/ })).toHaveAccessibleName(/family only/)

  // Family edition: the letter, its photo and the baptism.
  await page.goto('/index.html#/timeline')
  await expect(page.getByRole('radio', { name: 'Family edition' })).toHaveAttribute('aria-checked', 'true')
  await expect(page.getByRole('link', { name: /Rain and tamales/ })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'A baptism' })).toBeVisible()
  await page.getByRole('button', { name: /Hallmarks only/ }).click()
  await expect(page.getByRole('link', { name: /Rain and tamales/ })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'A baptism' })).toBeVisible()
  await page.getByRole('button', { name: 'Everything' }).click()

  await page.getByRole('link', { name: /Rain and tamales/ }).click()
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rain and tamales')
  await expect(page.locator('.letter-body img')).toHaveCount(1)
  await expect(page.getByRole('region', { name: /Hallmark: A baptism/ })).toBeVisible()

  // Public edition: the letter is public, but the baptism and its (now Family-only) photo are not.
  await page.getByRole('radio', { name: 'Public edition' }).click()
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Rain and tamales')
  await expect(page.locator('.letter-body')).toContainText('It rained so hard')
  await expect(page.locator('.letter-body img')).toHaveCount(0)
  await expect(page.getByRole('region', { name: /Hallmark: A baptism/ })).toHaveCount(0)
  await page.getByRole('link', { name: 'Timeline' }).first().click()
  await expect(page.getByRole('link', { name: /Rain and tamales/ })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'A baptism' })).toHaveCount(0)

  // Leave the preview on the Family edition for anything that runs after.
  await page.getByRole('radio', { name: 'Family edition' }).click()
})
