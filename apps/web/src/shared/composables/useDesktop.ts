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

/** Opens the native file picker for several files. Empty when cancelled or not in the desktop app. */
export async function pickFiles(title: string, extensions: string[]): Promise<string[]> {
  if (!isDesktop()) return []
  const { open } = await import('@tauri-apps/plugin-dialog')
  const result = await open({
    multiple: true,
    title,
    filters: [{ name: 'Photos and videos', extensions }],
  })
  if (Array.isArray(result)) return result
  return typeof result === 'string' ? [result] : []
}

export type DropState = 'over' | 'leave' | 'drop'

/**
 * Desktop drag-and-drop: the window gives us real file and folder paths (the browser's own drop
 * events don't fire inside the desktop window). Returns a function that stops listening.
 */
export async function onDesktopDrop(handler: (state: DropState, paths: string[]) => void): Promise<() => void> {
  if (!isDesktop()) return () => {}
  const { getCurrentWebview } = await import('@tauri-apps/api/webview')
  return getCurrentWebview().onDragDropEvent((event) => {
    const p = event.payload
    if (p.type === 'enter' || p.type === 'over') handler('over', [])
    else if (p.type === 'leave') handler('leave', [])
    else if (p.type === 'drop') handler('drop', p.paths)
  })
}
