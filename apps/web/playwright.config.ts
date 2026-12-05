import { defineConfig, devices } from '@playwright/test'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'

// Starts the API (dev mode, isolated app-data) and the Vite dev server, then drives the studio UI.
const appData = join(tmpdir(), `journey-e2e-${process.pid}`)
process.env.E2E_LIBRARY_ROOT ??= join(tmpdir(), `journey-e2e-lib-${Date.now()}`)
// Maps are cut from this small real extract instead of the internet (--map-source, dev only).
const mapSource = fileURLToPath(new URL('./e2e/fixtures/test-city.pmtiles', import.meta.url))
// Exports are made from the classic-script build in dist-export (built first) and public/ (--web-dir, dev only).
// (No trailing slash: on Windows `\"` would escape the closing quote.)
const webDir = fileURLToPath(new URL('.', import.meta.url)).replace(/[\\/]$/, '')

export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  // One API process serves one open library at a time, so tests run one after another.
  workers: 1,
  fullyParallel: false,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? 'github' : 'list',
  use: { baseURL: 'http://localhost:5420', trace: 'retain-on-failure' },
  projects: [
    // First run needs an API with no library open, so it goes before anything that creates one.
    { name: 'first-run', testMatch: /setup\.spec\.ts/, use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } } },
    {
      name: 'chromium',
      testIgnore: /setup\.spec\.ts/,
      dependencies: ['first-run'],
      use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } },
    },
  ],
  webServer: [
    {
      command: `npm run build:export && dotnet run --project ../api/Journey.Api -- --dev --port 5421 --app-data "${appData}" --map-source "${mapSource}" --web-dir "${webDir}"`,
      url: 'http://127.0.0.1:5421/api/system/health',
      timeout: 180_000,
      reuseExistingServer: !process.env.CI,
    },
    {
      command: 'npx vite --port 5420 --strictPort',
      url: 'http://localhost:5420/studio.html',
      timeout: 60_000,
      reuseExistingServer: !process.env.CI,
    },
  ],
})
