import { expect, test } from '@playwright/test'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

test('add a companion, then a transfer with them, then rename the journey', async ({ page, request }) => {
  const create = await request.post('/api/library/create', {
    data: {
      path: join(tmpdir(), `journey-e2e-edit-${Date.now()}`),
      journey: {
        templateKey: 'mission', personName: 'Test Person', journeyName: 'Test Journey',
        startDate: '2026-01-05', lengthMonths: 24, chapterLengthWeeks: 6, timeZoneId: 'America/Denver',
      },
    },
  })
  expect(create.ok()).toBeTruthy()

  // People
  await page.goto('/studio.html#/people')
  await page.getByLabel('Name', { exact: true }).fill('Companion A')
  await page.getByLabel('Hide name in public').check()
  await page.getByRole('button', { name: 'Add', exact: true }).click()
  const people = page.getByRole('list', { name: 'People' })
  await expect(people).toContainText('Companion A')
  await expect(people).toContainText('name hidden in public')

  // Transfers: the add form is pre-filled with the next number and dates.
  await page.getByRole('link', { name: /Areas & transfers/ }).click()
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Areas & transfers')
  await page.getByRole('button', { name: 'Add transfer' }).click()
  await expect(page.getByLabel('Name', { exact: true })).toHaveValue('Transfer 1')
  await expect(page.getByLabel('Start date')).toHaveValue('2026-01-05')
  await expect(page.getByLabel('End date')).toHaveValue('2026-02-15')
  await page.getByLabel('Companion A').check()
  await page.getByLabel("Companion A's role").selectOption('Trainer')
  await page.getByRole('button', { name: 'Save' }).click()

  const transfer = page.getByRole('listitem').filter({ hasText: 'Transfer 1' })
  await expect(transfer).toContainText('With Companion A (trainer)')

  // Bad dates get a plain explanation.
  await transfer.getByRole('button', { name: 'Edit Transfer 1' }).click()
  await page.getByLabel('End date').fill('2025-12-01')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('alert')).toContainText('The end date is before the start date.')
  await page.getByRole('button', { name: 'Cancel' }).click()

  // Journey details
  await page.getByRole('link', { name: 'Settings' }).click()
  await page.getByLabel('Their name').fill('Renamed Person')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('status')).toHaveText('Saved.')
  await page.reload()
  await expect(page.getByLabel('Their name')).toHaveValue('Renamed Person')
})
