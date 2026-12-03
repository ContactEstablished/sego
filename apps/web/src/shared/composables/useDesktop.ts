/** Bridges to the Tauri shell when running inside it; everything degrades gracefully in a browser. */
export function isDesktop(): boolean {
  return typeof window !== 'undefined' && '__TAURI_INTERNALS__' in window
}

/** Opens the native folder picker. Returns null when cancelled or when not running in the desktop app. */
export async function pickFolder(title: string): Promise<string | null> {
  if (!isDesktop()) return null
  const { open } = await import('@tauri-apps/plugin-dialog')
  const result = await open({ directory: true, multiple: false, title })
  return typeof result === 'string' ? result : null
}
