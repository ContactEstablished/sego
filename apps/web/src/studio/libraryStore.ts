import { defineStore } from 'pinia'
import { ref } from 'vue'
import { api } from '@shared/api/client'
import type { LibraryStatus } from '@shared/api/types'
import type { JourneyTemplate } from '@shared/terms/useTerms'
import { setTemplate } from '@shared/terms/useTerms'

export const useLibraryStore = defineStore('library', () => {
  const status = ref<LibraryStatus | null>(null)

  async function refresh(): Promise<LibraryStatus> {
    status.value = await api.get<LibraryStatus>('/api/library')
    const key = status.value.journey?.templateKey
    if (key) {
      setTemplate(await api.get<JourneyTemplate>(`/api/templates/${encodeURIComponent(key)}`))
    }
    return status.value
  }

  return { status, refresh }
})
