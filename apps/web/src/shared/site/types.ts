// The follower site's data (apps/api Journey.Core/Site/SiteModels.cs). Already filtered for the
// edition: nothing Private, nothing hidden, no names that asked not to be shown in public.
import type { ChapterKind, ChapterPersonRole, MediaKind, Visibility } from '@shared/api/types'

export type Edition = 'Family' | 'Public'

export interface SiteJourney {
  templateKey: string
  personTitle: string | null
  personName: string
  journeyName: string
  siteTitle: string | null
  mainCity: string | null
  homeCity: string | null
  startDate: string
  plannedEndDate: string | null
  timeZoneId: string
  edition: Edition
}

export interface SiteChapter {
  id: string
  kind: ChapterKind
  number: number | null
  name: string
  startDate: string
  endDate: string | null
  people: { name: string; role: ChapterPersonRole }[]
}

export interface SiteMedia {
  id: string
  kind: MediaKind
  width: number | null
  height: number | null
  caption: string | null
  takenAtLocal: string | null
  durationMs: number | null
}

export interface SiteLetterSummary {
  key: string
  week: number
  pDayDate: string
  title: string
  excerpt: string
  chapterId: string | null
  photos: number
  videos: number
  voiceNotes: number
  readMinutes: number
  visibility: Visibility
  cover: SiteMedia | null
}

export interface SiteHallmark {
  id: string
  type: string
  label: string
  date: string
  title: string
  description: string | null
  starred: boolean
  visibility: Visibility
  chapterId: string | null
  letterKey: string | null
  photos: number
  videos: number
  media: SiteMedia[]
  computed: boolean
}

export interface SitePhotoDay {
  date: string
  chapterId: string | null
  title: string | null
  photos: number
  videos: number
  media: SiteMedia[]
}

export interface SiteTimeline {
  journey: SiteJourney
  chapters: SiteChapter[]
  letters: SiteLetterSummary[]
  hallmarks: SiteHallmark[]
  photoDays: SitePhotoDay[]
}

export interface SiteLetterLink {
  key: string
  week: number
  pDayDate: string
  title: string
}

export interface SiteLetter {
  journey: SiteJourney
  summary: SiteLetterSummary
  bodyMarkdown: string
  media: SiteMedia[]
  inlineIds: string[]
  hallmarks: SiteHallmark[]
  chapter: SiteChapter | null
  previous: SiteLetterLink | null
  next: SiteLetterLink | null
  nextExpected: string | null
}

export type MediaSize = 'thumb' | 'web' | 'original'

/** Where the site gets its data: the API for the in-app preview, static files in an export (Phase 4). */
export interface SiteDataSource {
  readonly edition: Edition
  timeline(): Promise<SiteTimeline>
  letter(key: string): Promise<SiteLetter>
  mediaUrl(id: string, size: MediaSize): string
}
