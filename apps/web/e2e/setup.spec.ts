import { expect, test } from '@playwright/test'

test('first run: journey details, then create a library', async ({ page }) => {
  await page.goto('/studio.html')
  await expect(page).toHaveURL(/#\/setup/)
  await expect(page.getByRole('heading', { level: 1 })).toContainText('About the')

  // Validation explains what's missing.
  await page.getByRole('button', { name: /continue/i }).click()
  await expect(page.getByRole('alert')).toContainText('Please fill in')

  await page.getByLabel('Their name').fill('Test Person')
  await page.getByLabel(/name$/i).nth(1).fill('Test Journey')
  await page.getByLabel('Start date').fill('2026-01-05')
  await page.getByRole('button', { name: /continue/i }).click()

  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Where to keep everything')
  await page.getByLabel('New library folder').fill(process.env.E2E_LIBRARY_ROOT!)
  await page.getByRole('button', { name: 'Create library' }).click()

  // Step 3 is the offline map; it can be skipped and done later.
  await expect(page.getByRole('heading', { level: 1, name: 'Offline map' })).toBeVisible()
  await expect(page.getByLabel('Main city of the mission')).toBeVisible()
  await page.getByRole('button', { name: 'Go to the Inbox' }).click()
  await expect(page).toHaveURL(/#\/inbox/)
  await expect(page.getByRole('navigation', { name: 'Studio' })).toContainText('Letters')
})

test('follower site shows its tabs', async ({ page }) => {
  await page.goto('/index.html')
  for (const tab of ['This week', 'Map', 'Timeline', 'Letters', 'Highlights']) {
    await expect(page.getByRole('navigation', { name: 'Site' }).first().getByRole('link', { name: tab })).toBeVisible()
  }
})
