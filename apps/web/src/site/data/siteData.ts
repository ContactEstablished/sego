import { ref, shallowRef } from 'vue'
import { api } from '@shared/api/client'
import type { Edition, MediaSize, SiteDataSource, SiteLetter, SiteMap, SiteMapFile, SiteTimeline } from '@shared/site/types'
import { setTemplate, type JourneyTemplate } from '@shared/terms/useTerms'

/**
 * In-app preview: the site reads the API, which filters everything through the same edition
 * filter the exporter uses. (Phase 4 adds a StaticSource that reads an export's data files.)
 */
export class ApiSource implements SiteDataSource {
  constructor(readonly edition: Edition) {}

  timeline(): Promise<SiteTimeline> {
    return api.get<SiteTimeline>(`/api/site/timeline?edition=${this.edition}`)
  }

  letter(key: string): Promise<SiteLetter> {
    return api.get<SiteLetter>(`/api/site/letters/${encodeURIComponent(key)}?edition=${this.edition}`)
  }

  map(): Promise<SiteMap> {
    return api.get<SiteMap>(`/api/site/map?edition=${this.edition}`)
  }

  mediaUrl(id: string, size: MediaSize): string {
    return `/api/media/${id}/${size}`
  }

  mapFileUrl(file: SiteMapFile): string {
    return `/api/maps/files/${file.id}`
  }
}

const EDITION_KEY = 'journey.previewEdition'

function initialEdition(): Edition {
  try {
    return localStorage.getItem(EDITION_KEY) === 'Public' ? 'Public' : 'Family'
  } catch {
    return 'Family'
  }
}

/** True when the site is the in-app preview (served by the API) rather than an exported copy. */
export const isPreview = true

export const edition = ref<Edition>(initialEdition())
export const source = shallowRef<SiteDataSource>(new ApiSource(edition.value))

export function setEdition(next: Edition): void {
  edition.value = next
  source.value = new ApiSource(next)
  try {
    localStorage.setItem(EDITION_KEY, next)
  } catch {
    /* private browsing: the choice just isn't remembered */
  }
}

let loadedTemplate: string | null = null

/** Words come from the journey's template (mission is only the default until we know). */
export async function useJourneyTemplate(key: string): Promise<void> {
  if (loadedTemplate === key) return
  loadedTemplate = key
  try {
    setTemplate(await api.get<JourneyTemplate>(`/api/templates/${encodeURIComponent(key)}`))
  } catch {
    /* keep the default wording */
  }
}
