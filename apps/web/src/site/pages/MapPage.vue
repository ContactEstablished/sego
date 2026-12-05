<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import { useRoute } from 'vue-router'
import { Marker, type Map as MlMap, type MapLayerMouseEvent } from 'maplibre-gl'
import { toUserError, type UserFacingError } from '@shared/api/client'
import MapCanvas from '@shared/map/MapCanvas.vue'
import StaticMap, { type StaticStar, type StaticStop } from '@shared/map/StaticMap.vue'
import { boundsOf, type Bounds } from '@shared/map/basemap'
import { setAreas, setPhotoCounts, setRoute, type AreaShape, type CountPoint } from '@shared/map/overlays'
import type { SiteMap, SiteMapHallmark } from '@shared/site/types'
import { useTerms } from '@shared/terms/useTerms'
import { isPreview, source } from '../data/siteData'
import { dateRange, plural, shortDate } from '../format'
import { areaRows, chronological, chaptersUpTo, photoPoints, tripBounds as tripBoundsOf } from '../map/mapModel'

const { t } = useTerms()
const route = useRoute()

const data = ref<SiteMap | null>(null)
const error = ref<UserFacingError | null>(null)
const view = ref<'city' | 'trip'>('city')
const layers = ref({ photos: true, letters: true, hallmarks: true })
const scrub = ref(0)
const selectedArea = ref<string | null>(typeof route.query.area === 'string' ? route.query.area : null)
const selectedHallmark = ref<SiteMapHallmark | null>(null)
const map = shallowRef<MlMap | null>(null)
let markers: Marker[] = []

const ordered = computed(() => chronological(data.value?.chapters ?? []))
const current = computed(() => ordered.value[scrub.value] ?? null)
const upTo = computed(() => chaptersUpTo(ordered.value, scrub.value))
const rows = computed(() => (data.value ? areaRows(data.value, ordered.value, scrub.value) : []))
const stats = computed(() => new Map((data.value?.chapterStats ?? []).map((s) => [s.chapterId, s])))
const maxPhotos = computed(() => Math.max(1, ...ordered.value.map((c) => stats.value.get(c.id)?.photos ?? 0)))

const file = computed(() => {
  const d = data.value
  if (!d) return null
  return view.value === 'trip' ? d.overview ?? d.city : d.city
})
const fileUrl = computed(() => (file.value ? source.value.mapFileUrl(file.value) : null))

// The zoomable map needs WebGL and a file it can read in pieces (not a folder opened from disk);
// otherwise an exported site shows the picture of the map made when it was built.
const webgl = (() => {
  try {
    const c = document.createElement('canvas')
    return !!(c.getContext('webgl2') ?? c.getContext('webgl'))
  } catch {
    return false
  }
})()
const zoomFailed = ref(false)
const zoomable = computed(() => !!file.value && webgl && !zoomFailed.value && source.value.canZoom(file.value))
const picture = computed(() => (file.value ? source.value.mapPicture(file.value) : null))

const tripBounds = computed<Bounds | null>(() => tripBoundsOf(data.value?.route ?? []))
const bounds = computed<Bounds | null>(() => {
  if (view.value === 'trip') return tripBounds.value ?? (data.value?.overview ? boundsOf(data.value.overview) : null)
  return data.value?.city ? boundsOf(data.value.city) : null
})

const cityName = computed(() => data.value?.journey.mainCity || 'City')
const mapLabel = computed(() => (view.value === 'city' ? `Map of ${cityName.value}` : `Map of the whole ${t('journey')}`))
const today = new Date().toISOString().slice(0, 10)
/** Still under way (no end date yet, or it ends today or later). */
function ongoing(c: { endDate: string | null } | null | undefined): boolean {
  return !!c && (c.endDate === null || c.endDate >= today)
}
const scrubText = computed(() => {
  const c = current.value
  if (!c) return ''
  return `${c.name}${ongoing(c) ? ' · now' : ''}`
})

// What's drawn on the map, shared by the zoomable map and the picture of it.
const areaShapes = computed<AreaShape[]>(() => {
  const d = data.value
  if (!d || view.value !== 'city') return []
  const visible = new Set(rows.value.map((r) => r.area.id))
  return d.areas.filter((a) => visible.has(a.id)).map((a) => {
    const row = rows.value.find((r) => r.area.id === a.id)
    const letters = layers.value.letters && row?.letters ? plural(row.letters, t('entry')) : ''
    return { ...a, caption: letters, selected: a.id === selectedArea.value || !!row?.current }
  })
})
const countPoints = computed<CountPoint[]>(() =>
  data.value && view.value === 'city' && layers.value.photos ? photoPoints(data.value, ordered.value, scrub.value) : [])
const shownHallmarks = computed<SiteMapHallmark[]>(() => {
  const d = data.value
  if (!d || view.value !== 'city' || !layers.value.hallmarks) return []
  return d.hallmarks.filter((h) => (h.chapterId === null ? upTo.value.atEnd : upTo.value.ids.has(h.chapterId)))
})
const routeStops = computed<StaticStop[]>(() => {
  const d = data.value
  if (!d || view.value !== 'trip') return []
  const first = d.route[0]
  return d.route.map((p, i) => ({
    key: `${p.kind}-${i}`, lat: p.lat, lon: p.lon, planned: p.planned,
    name: p.name || (p.kind === 'home' ? 'Home' : ''),
    // The way home ends where it started: one name tag is enough.
    showName: !(p.kind === 'return' && first?.kind === 'home' && first.lat === p.lat && first.lon === p.lon),
  }))
})
const staticStars = computed<StaticStar[]>(() =>
  shownHallmarks.value.map((h) => ({ key: h.id, lat: h.lat, lon: h.lon, label: `${h.label}: ${h.title}, ${shortDate(h.date)}` })))

function onStaticStar(id: string) {
  selectedHallmark.value = shownHallmarks.value.find((h) => h.id === id) ?? null
}

function drawOverlays() {
  const m = map.value
  if (!m || !data.value) return
  for (const mk of markers) mk.remove()
  markers = []
  setAreas(m, areaShapes.value)
  setPhotoCounts(m, countPoints.value, view.value === 'city' && layers.value.photos)
  setRoute(m, view.value === 'trip' ? data.value.route : [])
  for (const h of shownHallmarks.value) markers.push(starMarker(h).addTo(m))
  for (const p of routeStops.value) {
    if (p.showName) {
      const el = document.createElement('div')
      el.className = `route-stop${p.planned ? ' planned' : ''}`
      el.textContent = p.name
      markers.push(new Marker({ element: el, anchor: 'left', offset: [6, 0] }).setLngLat([p.lon, p.lat]).addTo(m))
    }
    const dot = document.createElement('div')
    dot.className = 'route-dot'
    markers.push(new Marker({ element: dot }).setLngLat([p.lon, p.lat]).addTo(m))
  }
}

function starMarker(h: SiteMapHallmark): Marker {
  const el = document.createElement('button')
  el.type = 'button'
  el.className = 'star-marker'
  el.textContent = '★'
  el.setAttribute('aria-label', `${h.label}: ${h.title}, ${shortDate(h.date)}`)
  el.addEventListener('click', (e) => {
    e.stopPropagation()
    selectedHallmark.value = h
  })
  return new Marker({ element: el }).setLngLat([h.lon, h.lat])
}

function onReady(m: MlMap) {
  map.value = m
  m.on('click', 'areas-fill', (e: MapLayerMouseEvent) => {
    const id = e.features?.[0]?.properties?.id as string | undefined
    if (id) selectedArea.value = id
  })
  drawOverlays()
}

function focusArea(id: string) {
  selectedArea.value = id
  const a = data.value?.areas.find((x) => x.id === id)
  if (a && map.value) map.value.flyTo({ center: [a.lon, a.lat], zoom: Math.max(map.value.getZoom(), 13) })
}

watch([layers, scrub, selectedArea, view], drawOverlays, { deep: true })
watch(view, () => { selectedHallmark.value = null })

onMounted(async () => {
  try {
    data.value = await source.value.map()
    scrub.value = Math.max(0, ordered.value.length - 1)
  } catch (e) {
    error.value = toUserError(e)
  }
})
onBeforeUnmount(() => {
  for (const mk of markers) mk.remove()
})
</script>

<template>
  <section class="map-page">
    <header class="head">
      <p class="eyebrow">Every {{ t('place') }}, by {{ t('chapter') }}</p>
      <h1>Map</h1>
    </header>

    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong> {{ error.whatToDo }}
    </div>

    <template v-else-if="data">
      <div class="controls">
        <div class="filters" role="group" aria-label="Map view">
          <button type="button" class="filter" :aria-pressed="view === 'city'" @click="view = 'city'">{{ cityName }}</button>
          <button type="button" class="filter" :aria-pressed="view === 'trip'" @click="view = 'trip'">Whole {{ t('journey') }}</button>
        </div>
        <div v-if="view === 'city'" class="filters" role="group" aria-label="Show on the map">
          <button type="button" class="filter" :aria-pressed="layers.photos" @click="layers.photos = !layers.photos">Photos</button>
          <button type="button" class="filter" :aria-pressed="layers.letters" @click="layers.letters = !layers.letters">{{ t('entries', { capitalize: true }) }}</button>
          <button type="button" class="filter" :aria-pressed="layers.hallmarks" @click="layers.hallmarks = !layers.hallmarks">
            <span class="star-ink" aria-hidden="true">★</span> {{ t('hallmarks', { capitalize: true }) }}
          </button>
        </div>
      </div>

      <div v-if="!file && view === 'city'" class="card empty">
        <h2>The map isn't ready yet</h2>
        <p v-if="isPreview" class="secondary">
          Download the offline map in the studio under {{ t('places', { capitalize: true }) }} &amp; {{ t('chapters') }}.
        </p>
      </div>

      <div v-else class="layout">
        <div class="map-col">
          <div class="map-box">
            <MapCanvas v-if="zoomable || (!file && isPreview)" :file-url="fileUrl" :bounds="bounds" :max-zoom="view === 'trip' ? 9 : 17"
                       :label="mapLabel" @ready="onReady" @failed="zoomFailed = true" />
            <StaticMap v-else-if="picture" :picture="picture" :url="picture.url" :label="mapLabel" :areas="areaShapes" :points="countPoints"
                       :stars="staticStars" :route="routeStops" @area="(id: string) => (selectedArea = id)" @star="onStaticStar" />
            <div v-else class="card no-map" role="region" :aria-label="mapLabel">
              <p>The map isn’t included in this copy of the site. The list of {{ t('places') }} is beside it.</p>
            </div>
            <div v-if="selectedHallmark" class="card hallmark-card" role="dialog" :aria-label="selectedHallmark.title">
              <p class="eyebrow"><span class="star-ink" aria-hidden="true">★</span> {{ selectedHallmark.label }} · {{ shortDate(selectedHallmark.date) }}</p>
              <strong>{{ selectedHallmark.title }}</strong>
              <p class="secondary">
                {{ [selectedHallmark.areaName, selectedHallmark.photos ? plural(selectedHallmark.photos, 'photo') : '', selectedHallmark.visibility === 'Family' ? 'family only' : ''].filter(Boolean).join(' · ') }}
              </p>
              <RouterLink v-if="selectedHallmark.letterKey" :to="`/letter/${selectedHallmark.letterKey}`">
                Read the week {{ selectedHallmark.letterKey.split('-')[0] }} {{ t('entry') }}
              </RouterLink>
              <button type="button" class="btn btn-secondary" @click="selectedHallmark = null">Close</button>
            </div>
          </div>

          <ul v-if="view === 'city'" class="legend" aria-label="Legend">
            <li><span class="key exact" aria-hidden="true" /> Photos (place rounded to about 1 km)</li>
            <li><span class="key approx" aria-hidden="true" /> Photos without GPS, counted in the {{ t('place') }} served that day</li>
            <li><span class="star-ink" aria-hidden="true">★</span> Starred {{ t('hallmark') }}</li>
            <li class="secondary">Homes and the apartment are never pinned.</li>
          </ul>
          <ul v-else class="legend" aria-label="Legend">
            <li><span class="key line" aria-hidden="true" /> So far</li>
            <li><span class="key dashed" aria-hidden="true" /> Still to come</li>
          </ul>

          <div v-if="ordered.length > 1 && view === 'city'" class="scrubber">
            <div class="bars" aria-hidden="true">
              <span v-for="(c, i) in ordered" :key="c.id" class="bar" :class="{ on: i <= scrub, now: i === scrub }"
                    :style="{ height: `${8 + 36 * ((stats.get(c.id)?.photos ?? 0) / maxPhotos)}px` }">
                <span v-if="stats.get(c.id)?.starredHallmarks" class="bar-star">★</span>
              </span>
            </div>
            <label for="scrub" class="scrub-label">Up to: <strong>{{ scrubText }}</strong></label>
            <input id="scrub" v-model.number="scrub" type="range" min="0" :max="ordered.length - 1" step="1" :aria-valuetext="scrubText" />
          </div>
        </div>

        <aside v-if="view === 'city'" class="side">
          <h2 class="side-title">{{ t('places', { capitalize: true }) }} · newest first</h2>
          <p v-if="rows.length === 0" class="secondary">No {{ t('places') }} on the map yet.</p>
          <ul class="areas">
            <li v-for="r in rows" :key="r.area.id">
              <button type="button" class="area" :class="{ selected: selectedArea === r.area.id, current: r.current }" @click="focusArea(r.area.id)">
                <span class="dot" :style="{ background: r.area.color }" aria-hidden="true" />
                <span class="area-text">
                  <strong>{{ r.area.name }}</strong>
                  <span class="secondary">{{ r.chapters.map((c) => c.name).join(', ') }}{{ r.current && ongoing(current) ? ' · now' : '' }}</span>
                  <span v-if="r.companions.length" class="secondary">With {{ r.companions.join(', ') }}</span>
                  <span v-if="r.from" class="secondary">{{ dateRange(r.from, r.to) }}</span>
                </span>
                <span class="area-count">{{ r.photos }}<span class="sr-only"> photos</span></span>
              </button>
            </li>
          </ul>
        </aside>
      </div>
    </template>

    <p v-else class="secondary">Loading the map…</p>
  </section>
</template>

<style scoped>
.map-page { display: grid; gap: 20px; }
.head { display: grid; gap: 8px; }
.head h1 { font-size: calc(44px * var(--scale)); }
.problem { border-color: var(--accent); }
.controls { display: flex; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
.filters { display: flex; gap: 8px; flex-wrap: wrap; }
.filter {
  display: inline-flex; align-items: center; gap: 8px; min-height: 44px; padding: 0 16px; border-radius: 999px;
  border: 1.5px solid var(--ink); background: transparent; color: var(--ink); font: 600 15px/1 var(--f-ui); cursor: pointer;
}
.filter[aria-pressed='true'] { background: var(--ink); color: var(--page); }
.filter:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.star-ink { color: var(--star); }
.layout { display: grid; grid-template-columns: minmax(0, 1fr) 300px; gap: 24px; align-items: start; }
@media (max-width: 860px) { .layout { grid-template-columns: 1fr; } }
.map-col { display: grid; gap: 12px; }
.map-box { position: relative; height: min(70vh, 620px); }
.map-box:has(.static-map), .map-box:has(.no-map) { height: auto; }
.no-map p { margin: 0; }
.hallmark-card {
  position: absolute; left: 12px; bottom: 36px; max-width: 320px; display: grid; gap: 6px;
  box-shadow: 0 6px 20px rgba(0, 0, 0, 0.18);
}
.hallmark-card p { margin: 0; }
.legend { list-style: none; margin: 0; padding: 0; display: flex; flex-wrap: wrap; gap: 6px 18px; font: 500 14px/1.4 var(--f-ui); color: var(--ink); }
.legend li { display: inline-flex; align-items: center; gap: 8px; }
.key { display: inline-block; width: 14px; height: 14px; border-radius: 50%; border: 2px solid var(--accent); }
.key.exact { background: var(--accent); }
.key.approx { background: var(--card); }
.key.line { width: 22px; height: 0; border-radius: 0; border: 0; border-top: 3px solid var(--accent); }
.key.dashed { width: 22px; height: 0; border-radius: 0; border: 0; border-top: 3px dashed var(--upcoming); }
.scrubber { display: grid; gap: 6px; }
.bars { display: flex; align-items: flex-end; gap: 4px; height: 48px; }
.bar { position: relative; flex: 1; border-radius: 3px 3px 0 0; background: var(--upcoming); }
.bar.on { background: var(--ink); }
.bar.now { background: var(--accent); }
.bar-star { position: absolute; top: -18px; left: 50%; transform: translateX(-50%); color: var(--star); font-size: 13px; }
.scrub-label { font: 500 15px/1.3 var(--f-ui); }
.scrubber input { width: 100%; min-height: 44px; accent-color: var(--accent); }
.side { display: grid; gap: 10px; }
.side-title { font: 600 14px/1.2 var(--f-ui); text-transform: uppercase; letter-spacing: .08em; color: var(--ink-2); margin: 0; }
.areas { list-style: none; margin: 0; padding: 0; display: grid; gap: 6px; }
.area {
  width: 100%; display: grid; grid-template-columns: auto 1fr auto; gap: 10px; align-items: start; text-align: left;
  padding: 10px 12px; min-height: 44px; border: 1px solid var(--line); border-radius: var(--r-card); background: var(--card);
  color: var(--ink); font: 500 15px/1.35 var(--f-ui); cursor: pointer;
}
.area.current { background: var(--tint); }
.area.selected { border-color: var(--ink); }
.area:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.area-text { display: grid; gap: 2px; }
.area-count { font: 700 15px/1.3 var(--f-ui); }
.dot { width: 12px; height: 12px; border-radius: 50%; margin-top: 4px; }
.empty h2 { margin: 0 0 6px; }
:deep(.star-marker) {
  width: 34px; height: 34px; border-radius: 50%; border: 2px solid var(--card); background: var(--star); color: var(--star-ink);
  font: 700 18px/1 var(--f-ui); cursor: pointer; box-shadow: 0 2px 6px rgba(0, 0, 0, 0.25);
}
:deep(.star-marker:focus-visible) { outline: 3px solid var(--accent); outline-offset: 2px; }
:deep(.route-stop) {
  padding: 3px 8px; border-radius: 999px; background: var(--card); color: var(--ink); border: 1px solid var(--line);
  font: 600 13px/1.2 var(--f-ui); white-space: nowrap;
}
:deep(.route-stop.planned) { color: var(--ink-2); border-style: dashed; }
:deep(.route-dot) { width: 12px; height: 12px; border-radius: 50%; background: var(--accent); border: 2px solid var(--card); }
</style>
