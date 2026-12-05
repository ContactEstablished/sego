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
  areaId: string | null
  placeName: string | null
}

export interface SiteAreaRef {
  id: string
  name: string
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
  area: SiteAreaRef | null
}

// ---- Map page. Coordinates are already coarsened (about 1 km) by the site builder. ----

export interface SiteMapFile {
  id: string
  kind: 'City' | 'Overview'
  minLon: number
  minLat: number
  maxLon: number
  maxLat: number
  maxZoom: number
}

export interface SiteAreaCount {
  chapterId: string | null
  photos: number
  videos: number
}

export interface SiteArea {
  id: string
  name: string
  color: string
  polygonGeoJson: string
  lat: number
  lon: number
  chapterIds: string[]
  counts: SiteAreaCount[]
}

export interface SitePhotoCluster {
  lat: number
  lon: number
  chapterId: string | null
  photos: number
  videos: number
  cover: SiteMedia
}

export interface SiteMapHallmark {
  id: string
  label: string
  title: string
  date: string
  lat: number
  lon: number
  chapterId: string | null
  letterKey: string | null
  photos: number
  visibility: Visibility
  areaName: string | null
}

export interface SiteMapLetter {
  key: string
  week: number
  title: string
  pDayDate: string
  chapterId: string | null
  areaId: string
}

export interface SiteRoutePoint {
  kind: 'home' | 'place' | 'city' | 'return'
  name: string
  lat: number
  lon: number
  date: string | null
  chapterId: string | null
  planned: boolean
}

export interface SiteChapterStat {
  chapterId: string
  photos: number
  letters: number
  starredHallmarks: number
}

export interface SiteMap {
  journey: SiteJourney
  chapters: SiteChapter[]
  chapterStats: SiteChapterStat[]
  areas: SiteArea[]
  photos: SitePhotoCluster[]
  hallmarks: SiteMapHallmark[]
  letters: SiteMapLetter[]
  route: SiteRoutePoint[]
  city: SiteMapFile | null
  overview: SiteMapFile | null
  cityLat: number | null
  cityLon: number | null
}

// ---- "This week" home page. ----

export interface SiteHomeLetter {
  summary: SiteLetterSummary
  greeting: string | null
  teaser: string
  area: SiteAreaRef | null
  chapterName: string | null
}

export interface SiteNow {
  chapter: SiteChapter
  area: SiteAreaRef | null
  week: number
  nextEntryDay: string | null
  chapterCount: number | null
}

export type ProgressState = 'Past' | 'Current' | 'Future'

export interface SiteProgressChapter {
  id: string
  kind: ChapterKind
  number: number | null
  name: string
  startDate: string
  endDate: string | null
  state: ProgressState
  starredHallmarks: number
  otherHallmarks: number
  /** Still to come and not in the library yet (id is empty). */
  planned: boolean
}

export interface SiteProgressMark {
  date: string
  chapterId: string | null
  title: string
  starred: boolean
}

export interface SiteProgress {
  startDate: string
  endDate: string | null
  today: string
  halfway: string | null
  monthsIn: number
  monthsTotal: number | null
  chapters: SiteProgressChapter[]
  marks: SiteProgressMark[]
}

export interface SiteStats {
  monthsIn: number
  chapters: number
  areas: number
  companions: number
  starredHallmarks: number
  letters: number
  photos: number
}

export interface SiteHome {
  journey: SiteJourney
  today: string
  latest: SiteHomeLetter | null
  heroPhoto: SiteMedia | null
  now: SiteNow | null
  progress: SiteProgress
  stats: SiteStats
  hallmarks: SiteHallmark[]
  photos: SiteMedia[]
  photosFrom: string | null
  photosTo: string | null
}

/** A picture of a map made at export time, for sites opened from a folder. Edges are exact (Web Mercator). */
export interface MapPicture {
  url: string
  west: number
  south: number
  east: number
  north: number
  width: number
  height: number
}

export type MediaSize = 'thumb' | 'web' | 'original'

/** Where the site gets its data: the API for the in-app preview, the data files in an export. */
export interface SiteDataSource {
  readonly edition: Edition
  home(): Promise<SiteHome>
  timeline(): Promise<SiteTimeline>
  letter(key: string): Promise<SiteLetter>
  map(): Promise<SiteMap>
  mediaUrl(id: string, size: MediaSize): string
  /** Where the map viewer reads an offline map file (range requests). */
  mapFileUrl(file: SiteMapFile): string
  /** False when the zoomable map can't run here (opened from a folder, or not exported); show the picture. */
  canZoom(file: SiteMapFile): boolean
  /** The picture of this map made at export time, if any. */
  mapPicture(file: SiteMapFile): MapPicture | null
}
