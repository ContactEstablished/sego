import { ref, watchEffect } from 'vue'

export type ThemeName = 'keepsake' | 'starlight'
export const THEMES: readonly ThemeName[] = ['keepsake', 'starlight']

const STORAGE_KEY = 'journey.theme'

function readStored(): ThemeName | null {
  try {
    const v = localStorage.getItem(STORAGE_KEY)
    return v === 'keepsake' || v === 'starlight' ? v : null
  } catch {
    return null
  }
}

const theme = ref<ThemeName>(readStored() ?? 'keepsake')

/** Applies data-theme on <html>. Call once from each app entry. */
export function applyTheme(root: HTMLElement = document.documentElement): void {
  watchEffect(() => {
    root.dataset.theme = theme.value
  })
}

export function useTheme() {
  function setTheme(next: ThemeName, persist = true) {
    theme.value = next
    if (persist) {
      try { localStorage.setItem(STORAGE_KEY, next) } catch { /* private mode */ }
    }
  }
  return { theme, setTheme }
}
