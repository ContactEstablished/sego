import { ref, shallowRef } from 'vue'
import { api, UserFacingError } from '@shared/api/client'
import type {
  Edition, MapPicture, MediaSize, SiteDataSource, SiteHome, SiteLetter, SiteMap, SiteMapFile, SiteTimeline,
} from '@shared/site/types'
import { setTemplate, type JourneyTemplate } from '@shared/terms/useTerms'

/**
 * In-app preview: the site reads the API, which filters everything through the same edition
 * filter the exporter uses.
 */
export class ApiSource implements SiteDataSource {
  constructor(readonly edition: Edition) {}

  home(): Promise<SiteHome> {
    return api.get<SiteHome>(`/api/site/home?edition=${this.edition}`)
  }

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

  canZoom(): boolean {
    return true
  }

  mapPicture(): MapPicture | null {
    return null
  }
}

/** What an export's data/journey.js holds (Journey.Export SiteExporter). */
export interface ExportedSite {
  format: number
  builtAtUtc: string
  appName: string
  edition: Edition
  target: 'Website' | 'Folder'
  theme: 'keepsake' | 'starlight'
  template: JourneyTemplate | null
  home: SiteHome
  timeline: SiteTimeline
  map: SiteMap
  /** Photos with a thumbnail and web copy in media/t and media/w. */
  photos: string[]
  /** Voice notes: id → path. */
  audio: Record<string, string>
  /** Zoomable map files (website exports): map file id → path. */
  mapFiles: Record<string, string>
  mapImages: Partial<Record<'City' | 'Overview', MapPicture>>
}

declare global {
  interface Window {
    __JOURNEY__?: ExportedSite
    __JOURNEY_LETTER__?: (letter: SiteLetter) => void
  }
}

/** Shown where a photo or video isn't part of the export (videos, or a file that was missing). */
const NOT_INCLUDED = `data:image/svg+xml,${encodeURIComponent(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 4 3"><rect width="4" height="3" fill="#D9D2C5"/></svg>',
)}`

/**
 * An exported site: everything comes from data/journey.js, and each letter from its own
 * data/letters/<key>.js, loaded with a script tag (browsers refuse fetch() on file://).
 */
export class StaticSource implements SiteDataSource {
  readonly edition: Edition
  private readonly photos: Set<string>
  private readonly letters = new Map<string, Promise<SiteLetter>>()
  private readonly waiting = new Map<string, (letter: SiteLetter) => void>()

  constructor(private readonly data: ExportedSite, private readonly protocol = location.protocol) {
    this.edition = data.edition
    this.photos = new Set(data.photos)
    window.__JOURNEY_LETTER__ = (letter) => this.waiting.get(letter.summary.key)?.(letter)
  }

  home(): Promise<SiteHome> {
    return Promise.resolve(this.data.home)
  }

  timeline(): Promise<SiteTimeline> {
    return Promise.resolve(this.data.timeline)
  }

  map(): Promise<SiteMap> {
    return Promise.resolve(this.data.map)
  }

  letter(key: string): Promise<SiteLetter> {
    const known = this.data.timeline.letters.some((l) => l.key === key)
    if (!known) return Promise.reject(new UserFacingError("That letter isn't on this site.", 'Go back to the timeline.'))
    let pending = this.letters.get(key)
    if (!pending) {
      pending = new Promise<SiteLetter>((resolve, reject) => {
        this.waiting.set(key, (letter) => {
          this.waiting.delete(key)
          resolve(letter)
        })
        const script = document.createElement('script')
        script.src = `data/letters/${encodeURIComponent(key)}.js`
        script.onerror = () => {
          this.waiting.delete(key)
          this.letters.delete(key)
          reject(new UserFacingError("That letter couldn't be opened.", 'Check that the whole site folder was copied, then reload the page.'))
        }
        document.head.appendChild(script)
      })
      this.letters.set(key, pending)
    }
    return pending
  }

  mediaUrl(id: string, size: MediaSize): string {
    if (size === 'original') return this.data.audio[id] ?? NOT_INCLUDED
    return this.photos.has(id) ? `media/${size === 'thumb' ? 't' : 'w'}/${id}.jpg` : NOT_INCLUDED
  }

  mapFileUrl(file: SiteMapFile): string {
    return this.data.mapFiles[file.id] ?? ''
  }

  /** The zoomable map reads its file in pieces, which a folder opened from disk can't do. */
  canZoom(file: SiteMapFile): boolean {
    return this.protocol !== 'file:' && file.id in this.data.mapFiles
  }

  mapPicture(file: SiteMapFile): MapPicture | null {
    return this.data.mapImages[file.kind] ?? null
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

/** The export's data, when this page is an exported site rather than the in-app preview. */
export const exported: ExportedSite | null = typeof window !== 'undefined' ? window.__JOURNEY__ ?? null : null

/** True when the site is the in-app preview (served by the API) rather than an exported copy. */
export const isPreview = exported === null

export const edition = ref<Edition>(exported?.edition ?? initialEdition())
export const source = shallowRef<SiteDataSource>(exported ? new StaticSource(exported) : new ApiSource(edition.value))

export function setEdition(next: Edition): void {
  if (!isPreview) return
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
  if (exported) {
    if (exported.template) setTemplate(exported.template)
    return
  }
  try {
    setTemplate(await api.get<JourneyTemplate>(`/api/templates/${encodeURIComponent(key)}`))
  } catch {
    /* keep the default wording */
  }
}
