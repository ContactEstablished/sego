<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { MapBoxRequest, MapPlan, MapsStatus, Place } from '@shared/api/types'
import { useTerms } from '@shared/terms/useTerms'
import { useLibraryStore } from '../libraryStore'
import PlacePicker from './PlacePicker.vue'

/**
 * Picks the main city (and home town) from the offline place list, shows the exact download size
 * for the chosen map size, and downloads the city + overview maps with progress and cancel.
 */
const emit = defineEmits<{ done: [] }>()

const { t } = useTerms()
const library = useLibraryStore()
const WIDTHS = [10, 20, 30, 50, 80, 120, 200, 300, 500] as const

const center = ref<{ lat: number; lon: number } | null>(null)
const widthIndex = ref(2)
const plan = ref<MapPlan | null>(null)
const planning = ref(false)
const status = ref<MapsStatus | null>(null)
const error = ref<UserFacingError | null>(null)
let planTimer: ReturnType<typeof setTimeout> | undefined
let pollTimer: ReturnType<typeof setTimeout> | undefined
let planSeq = 0

const journey = computed(() => library.status?.journey ?? null)
const widthKm = computed(() => WIDTHS[widthIndex.value] ?? 30)
const job = computed(() => status.value?.job ?? null)
const running = computed(() => job.value?.status === 'Running')
const cityFile = computed(() => status.value?.files.find((f) => f.kind === 'City') ?? null)
const percent = computed(() => {
  const j = job.value
  return j && j.bytesTotal > 0 ? Math.min(100, Math.round((j.bytesDone / j.bytesTotal) * 100)) : 0
})

function mb(bytes: number): string {
  const v = bytes / 1024 / 1024
  return v < 1 ? 'under 1 MB' : `about ${v < 10 ? v.toFixed(1) : Math.round(v)} MB`
}

const detail = computed(() => {
  const z = plan.value?.maxZoom ?? 15
  if (z >= 15) return 'Full street detail.'
  if (z === 14) return 'Street detail, a little less when zoomed all the way in.'
  return 'Less detail: streets show when you zoom in less far. Make the area smaller for full detail.'
})

async function loadStatus() {
  status.value = await api.get<MapsStatus>('/api/maps')
}

function request(): MapBoxRequest | null {
  return center.value ? { centerLat: center.value.lat, centerLon: center.value.lon, widthKm: widthKm.value } : null
}

function schedulePlan() {
  clearTimeout(planTimer)
  planTimer = setTimeout(runPlan, 350)
}

async function runPlan() {
  const city = request()
  if (!city) return
  const mine = ++planSeq
  planning.value = true
  try {
    const p = await api.post<MapPlan>('/api/maps/plan', { kind: 'City', city })
    if (mine === planSeq) {
      plan.value = p
      error.value = null
    }
  } catch (e) {
    if (mine === planSeq) {
      plan.value = null
      error.value = toUserError(e)
    }
  } finally {
    if (mine === planSeq) planning.value = false
  }
}

async function pickMain(p: Place) {
  try {
    await api.put('/api/journey/places', { main: { name: p.name, lat: p.lat, lon: p.lon } })
    await library.refresh()
    center.value = { lat: p.lat, lon: p.lon }
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function pickHome(p: Place) {
  try {
    await api.put('/api/journey/places', { home: { name: p.name, lat: p.lat, lon: p.lon } })
    await library.refresh()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function download() {
  const city = request()
  if (!city) return
  error.value = null
  try {
    await api.post('/api/maps/download', { city, overview: true })
    await poll()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function poll() {
  clearTimeout(pollTimer)
  try {
    await loadStatus()
  } catch (e) {
    error.value = toUserError(e)
    return
  }
  if (running.value) {
    pollTimer = setTimeout(poll, 500)
  } else if (job.value?.status === 'Succeeded') {
    emit('done')
  }
}

async function cancel() {
  await api.post('/api/maps/cancel')
  await poll()
}

watch(widthIndex, schedulePlan)
watch(center, schedulePlan)

onMounted(async () => {
  try {
    await loadStatus()
    const j = journey.value
    const file = cityFile.value
    if (file) {
      // Start from the map already downloaded.
      center.value = { lat: (file.minLat + file.maxLat) / 2, lon: (file.minLon + file.maxLon) / 2 }
      const km = (file.maxLat - file.minLat) * 111.32
      const nearest = WIDTHS.reduce((best, w, i) => (Math.abs(w - km) < Math.abs((WIDTHS[best] ?? 30) - km) ? i : best), 2)
      widthIndex.value = nearest
    } else if (j?.mainCityLat != null && j.mainCityLon != null) {
      center.value = { lat: j.mainCityLat, lon: j.mainCityLon }
    }
    if (running.value) await poll()
  } catch (e) {
    error.value = toUserError(e)
  }
})

onBeforeUnmount(() => {
  clearTimeout(planTimer)
  clearTimeout(pollTimer)
})
</script>

<template>
  <div class="map-download">
    <PlacePicker
      id="map-city"
      :label="`Main city of the ${t('journey')}`"
      hint="The map is centred here. Type a few letters and pick from the list."
      :current="journey?.mainCity"
      @pick="pickMain"
    />
    <PlacePicker
      id="map-home"
      label="Home town (optional)"
      hint="Used for the whole-journey map: home → training → mission → home."
      :current="journey?.homeCity"
      @pick="pickHome"
    />

    <div v-if="center" class="field">
      <label for="map-size">Map size: {{ widthKm }} km across</label>
      <input id="map-size" v-model.number="widthIndex" type="range" min="0" :max="WIDTHS.length - 1" step="1" :disabled="running" />
      <span class="hint">
        Make it big enough for every {{ t('place') }} you expect. A whole mission can be 200 km or more.
      </span>
    </div>

    <p v-if="center && plan" class="plan" role="status" aria-live="polite">
      <template v-if="plan.fits">
        <strong>Download: {{ mb(plan.sizeBytes) }}.</strong> {{ detail }}
      </template>
      <template v-else>{{ plan.problem }} Make the map smaller.</template>
    </p>
    <p v-else-if="center && planning" class="plan" role="status">Working out the size…</p>

    <p class="hint">
      The map comes from OpenStreetMap (via Protomaps) and is downloaded once. After that it works without the internet.
    </p>

    <div v-if="running && job" class="progress" role="status" aria-live="polite">
      <p>{{ job.message }} {{ percent }}%</p>
      <div class="bar" role="progressbar" :aria-valuenow="percent" aria-valuemin="0" aria-valuemax="100" aria-label="Map download">
        <span :style="{ width: `${percent}%` }" />
      </div>
      <button type="button" class="btn btn-secondary" @click="cancel">Cancel download</button>
    </div>
    <p v-else-if="job?.status === 'Succeeded'" class="ok" role="status">{{ job.message }}</p>
    <p v-else-if="job?.status === 'Cancelled'" class="hint" role="status">{{ job.message }}</p>

    <div v-if="error || job?.error" class="card problem" role="alert">
      <template v-if="error"><strong>{{ error.whatHappened }}</strong> {{ error.whatToDo }}</template>
      <template v-else>{{ job?.error }}</template>
    </div>

    <button
      v-if="!running"
      type="button"
      class="btn btn-primary"
      :disabled="!center || !plan?.fits || planning"
      @click="download"
    >
      {{ cityFile ? 'Download the map again' : 'Download the map' }}
    </button>
  </div>
</template>

<style scoped>
.map-download {
  display: grid;
  gap: 16px;
}
.plan {
  margin: 0;
  font: 500 15px/1.4 var(--f-ui);
}
.progress {
  display: grid;
  gap: 8px;
}
.progress p {
  margin: 0;
}
.bar {
  height: 10px;
  border-radius: 5px;
  background: var(--line);
  overflow: hidden;
}
.bar span {
  display: block;
  height: 100%;
  background: var(--accent);
  transition: width 0.2s;
}
.ok {
  margin: 0;
  color: var(--ink);
  font-weight: 600;
}
input[type='range'] {
  min-height: 44px;
}
</style>
