import config from '@app-config'

/** White-label settings from the repo's app.config.json (single source of truth). */
export const appConfig = config as {
  appName: string
  bundleId: string
  version: string
  defaultTheme: 'keepsake' | 'starlight'
  defaultAccent: string | null
  defaultTemplate: string
}
