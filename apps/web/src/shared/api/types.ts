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
}

export type ChapterInput = Omit<Chapter, 'id' | 'areaId'>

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
