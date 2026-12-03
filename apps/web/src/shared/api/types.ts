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
