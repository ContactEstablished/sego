export interface JourneySummary {
  id: string
  templateKey: string
  personTitle: string | null
  personName: string
  journeyName: string
  mainCity: string | null
  homeCity: string | null
  startDate: string
  plannedEndDate: string | null
  timeZoneId: string
  siteTitle: string | null
  themeJson: string | null
  mainCityLat: number | null
  mainCityLon: number | null
  homeLat: number | null
  homeLon: number | null
}

export interface LibraryStatus {
  open: boolean
  path: string | null
  journey: JourneySummary | null
  suggestedParent: string
}

export interface JourneyDetails {
  templateKey: string
  personTitle: string | null
  personName: string
  journeyName: string
  mainCity: string | null
  homeCity: string | null
  startDate: string
  lengthMonths: number | null
  chapterLengthWeeks: number | null
  timeZoneId: string
  siteTitle: string | null
}

export type Visibility = 'Public' | 'Family' | 'Private'
export type MediaKind = 'Photo' | 'Video' | 'Audio'

export interface MediaItem {
  id: string
  kind: MediaKind
  mimeType: string
  originalFileName: string
  width: number | null
  height: number | null
  takenAtUtc: string | null
  /** Journey-local time, "yyyy-MM-ddTHH:mm". */
  takenAtLocal: string | null
  /** Week 1 starts on the journey start date; 0 or less is before it. */
  week: number | null
  lat: number | null
  lon: number | null
  locationSource: string
  source: string
  caption: string | null
  starred: boolean
  visibility: Visibility
  hidden: boolean
  hasPreview: boolean
}

export interface MediaUpdate {
  ids: string[]
  starred?: boolean
  visibility?: Visibility
  hidden?: boolean
  caption?: string
}

export type JobStatus = 'Queued' | 'Running' | 'Succeeded' | 'Failed' | 'Cancelled'

export interface Job {
  id: string
  kind: string
  status: JobStatus
  total: number
  done: number
  imported: number
  duplicates: number
  problems: number
  progress: number
  summary: string | null
  error: string | null
  startedAt: string | null
  finishedAt: string | null
  problemFiles: { file: string; message: string }[]
  /** Letters made (or found again) from emails in this job. */
  letterIds: string[]
}

export type ChapterKind = 'Call' | 'Training' | 'Transfer' | 'Home' | 'Custom'
export type ChapterPersonRole = 'Companion' | 'Trainer' | 'Trainee' | 'Leader' | 'Other'
export type PersonRole = 'Companion' | 'Leader' | 'Member' | 'Family' | 'Other'

export interface ChapterPerson {
  personId: string
  role: ChapterPersonRole
}

export interface Chapter {
  id: string
  kind: ChapterKind
  number: number | null
  name: string
  startDate: string
  endDate: string | null
  areaId: string | null
  notes: string | null
  people: ChapterPerson[]
  /** For chapters outside the city map (e.g. the training place). */
  placeName: string | null
  placeLat: number | null
  placeLon: number | null
}

export type ChapterInput = Omit<Chapter, 'id'>

/** A place from the offline place list (GeoNames). */
export interface Place {
  label: string
  name: string
  region: string
  country: string
  countryCode: string
  lat: number
  lon: number
  timeZone: string
}

export interface Area {
  id: string
  name: string
  color: string
  polygonGeoJson: string
  lat: number
  lon: number
  chapterIds: string[]
  photos: number
}

export interface AreaInput {
  name: string
  color: string | null
  polygonGeoJson: string
}

export interface Coverage {
  exact: number
  byArea: number
  manual: number
  needsReview: number
}

export type MapFileKind = 'City' | 'Overview'

export interface MapFileInfo {
  id: string
  kind: MapFileKind
  url: string
  minLon: number
  minLat: number
  maxLon: number
  maxLat: number
  minZoom: number
  maxZoom: number
  sizeBytes: number
  sourceBuild: string
  downloadedAtUtc: string
}

export type MapJobStatus = 'Idle' | 'Running' | 'Succeeded' | 'Failed' | 'Cancelled'

export interface MapJob {
  status: MapJobStatus
  current: MapFileKind | null
  bytesDone: number
  bytesTotal: number
  message: string | null
  error: string | null
}

export interface MapsStatus {
  files: MapFileInfo[]
  job: MapJob
}

export interface MapBoxRequest {
  centerLat: number
  centerLon: number
  widthKm: number
}

export interface MapPlan {
  kind: MapFileKind
  build: string
  minLon: number
  minLat: number
  maxLon: number
  maxLat: number
  maxZoom: number
  sizeBytes: number
  tiles: number
  fits: boolean
  problem: string | null
}

export interface Person {
  id: string
  displayName: string
  role: PersonRole
  hideNameInPublic: boolean
}

export type PersonInput = Omit<Person, 'id'>

export interface JourneyUpdate {
  personTitle: string | null
  personName: string
  journeyName: string
  mainCity: string | null
  homeCity: string | null
  startDate: string
  plannedEndDate: string | null
  timeZoneId: string
  siteTitle: string | null
}

export type LetterMediaRole = 'Cover' | 'Inline' | 'Gallery'

export interface LetterSummary {
  id: string
  weekNumber: number
  pDayDate: string
  title: string
  excerpt: string
  /** Set only when the author picked one; null means "automatic by date". */
  chapterId: string | null
  effectiveChapterId: string | null
  visibility: Visibility
  mediaCount: number
  fromEmail: boolean
}

export interface LetterMedia {
  mediaId: string
  role: LetterMediaRole
  media: MediaItem
}

export interface Letter {
  id: string
  weekNumber: number
  pDayDate: string
  title: string
  bodyMarkdown: string
  chapterId: string | null
  effectiveChapterId: string | null
  visibility: Visibility
  sourceRelativePath: string | null
  media: LetterMedia[]
  hallmarks: { id: string; type: string; title: string; date: string }[]
}

export interface LetterInput {
  title: string | null
  pDayDate: string
  weekNumber: number | null
  chapterId: string | null
  bodyMarkdown: string
  visibility: Visibility
  /** Full ordered list of attached media; omit to leave unchanged. */
  media?: string[]
}

export interface WeekInfo {
  date: string
  weekNumber: number
  chapterId: string | null
  chapterName: string | null
}

export interface Hallmark {
  id: string
  type: string
  label: string
  customLabel: string | null
  date: string
  title: string
  description: string | null
  starred: boolean
  visibility: Visibility
  chapterId: string | null
  effectiveChapterId: string | null
  letterId: string | null
  media: MediaItem[]
}

export interface HallmarkInput {
  type: string
  customLabel: string | null
  date: string
  title: string | null
  description: string | null
  /** Omit to take the template's default for the type. */
  starred?: boolean | null
  visibility?: Visibility | null
  chapterId: string | null
  letterId: string | null
  media?: string[]
}

export interface HallmarkSaved {
  hallmark: Hallmark
  /** How many linked photos the type's privacy rule made more private (e.g. baptism → Family). */
  mediaMadePrivate: number
  madePrivateAs: Visibility | null
}

// ---- Export (Journey.Api/Export/ExportService.cs) ----

export type ExportEdition = 'Family' | 'Public'
export type ExportTarget = 'Website' | 'Folder'
export type ExportJobStatus = 'Idle' | 'Running' | 'Succeeded' | 'Failed' | 'Cancelled'

export interface ExportBuild {
  name: string
  edition: ExportEdition
  target: ExportTarget
  builtAtUtc: string
  bytes: number
  files: number
  letters: number
  photos: number
  voiceNotes: number
  missing: number
  zoomableMap: boolean
  mapPictures: boolean
}

export interface ExportJob {
  status: ExportJobStatus
  edition: ExportEdition | null
  target: ExportTarget | null
  done: number
  total: number
  message: string | null
  error: string | null
  result: ExportBuild | null
}

export interface ExportStatus {
  job: ExportJob
  builds: ExportBuild[]
  theme: 'keepsake' | 'starlight'
  mapPictures: { kind: MapFileKind; mapFileId: string; theme: string; width: number; height: number }[]
}
