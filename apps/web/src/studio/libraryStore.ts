import { defineStore } from 'pinia'
import { ref } from 'vue'
import { api } from '@shared/api/client'
import type { LibraryStatus } from '@shared/api/types'
import type { JourneyTemplate } from '@shared/terms/useTerms'
import { setTemplate } from '@shared/terms/useTerms'
import { useTheme } from '@shared/theme/useTheme'

/** The journey's saved look ({"theme": "keepsake" | "starlight", …}), if it has one. */
export function journeyTheme(themeJson: string | null | undefined): 'keepsake' | 'starlight' | null {
  try {
    const theme = (JSON.parse(themeJson ?? 'null') as { theme?: unknown } | null)?.theme
    return theme === 'keepsake' || theme === 'starlight' ? theme : null
  } catch {
    return null
  }
}

export const useLibraryStore = defineStore('library', () => {
  const status = ref<LibraryStatus | null>(null)

  async function refresh(): Promise<LibraryStatus> {
    status.value = await api.get<LibraryStatus>('/api/library')
    const saved = journeyTheme(status.value.journey?.themeJson)
    if (saved) useTheme().setTheme(saved)
    const key = status.value.journey?.templateKey
    if (key) {
      setTemplate(await api.get<JourneyTemplate>(`/api/templates/${encodeURIComponent(key)}`))
    }
    return status.value
  }

  return { status, refresh }
})
