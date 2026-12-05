<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { api, toUserError, UserFacingError } from '@shared/api/client'
import type { ExportBuild, ExportEdition, ExportStatus, ExportTarget, MapsStatus } from '@shared/api/types'
import FamilyPill from '@shared/components/FamilyPill.vue'
import { boundsOf } from '@shared/map/basemap'
import { captureMap } from '@shared/map/capture'
import type { SiteMap } from '@shared/site/types'
import { useTerms } from '@shared/terms/useTerms'
import { useTheme } from '@shared/theme/useTheme'
import { tripBounds } from '../../site/map/mapModel'

const { t } = useTerms()
const { theme } = useTheme()

const status = ref<ExportStatus | null>(null)
const maps = ref<MapsStatus | null>(null)
const edition = ref<ExportEdition>('Family')
const target = ref<ExportTarget>('Website')
const error = ref<UserFacingError | null>(null)
const note = ref<string | null>(null)
const preparing = ref<string | null>(null)
let poll: ReturnType<typeof setTimeout> | undefined

const job = computed(() => status.value?.job ?? null)
const running = computed(() => !!preparing.value || job.value?.status === 'Running')
const result = computed(() => (job.value?.status === 'Succeeded' ? job.value.result : null))
const percent = computed(() => {
  const j = job.value
  return j && j.total > 0 ? Math.round((100 * j.done) / j.total) : 0
})
const cityMap = computed(() => maps.value?.files.find((f) => f.kind === 'City') ?? null)
const mapMb = computed(() => {
  const total = (maps.value?.files ?? []).reduce((n, f) => n + f.sizeBytes, 0)
  return total ? Math.max(1, Math.round(total / 1048576)) : 0
})
const lastBuild = computed(() => {
  const out: Partial<Record<ExportEdition, ExportBuild>> = {}
  for (const b of status.value?.builds ?? []) out[b.edition] ??= b
  return out
})

function size(bytes: number): string {
  return bytes >= 1048576 ? `${(bytes / 1048576).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`
}
function when(iso: string): string {
  return new Date(iso).toLocaleString(undefined, { weekday: 'short', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' })
}
function contents(b: ExportBuild): string {
  return [
    `${b.letters} ${b.letters === 1 ? t('entry') : t('entries')}`,
    `${b.photos} photo${b.photos === 1 ? '' : 's'}`,
    b.voiceNotes ? `${b.voiceNotes} voice note${b.voiceNotes === 1 ? '' : 's'}` : '',
    b.zoomableMap ? 'zoomable map' : b.mapPictures ? 'map pictures' : '',
  ].filter(Boolean).join(' · ')
}

async function load() {
  try {
    const [s, m] = await Promise.all([api.get<ExportStatus>('/api/export'), api.get<MapsStatus>('/api/maps')])
    status.value = s
    maps.value = m
    if (s.job.status === 'Running') schedule()
  } catch (e) {
    error.value = toUserError(e)
  }
}

function schedule() {
  clearTimeout(poll)
  poll = setTimeout(async () => {
    try {
      status.value = await api.get<ExportStatus>('/api/export')
      if (status.value.job.status === 'Running') schedule()
    } catch (e) {
      error.value = toUserError(e)
    }
  }, 400)
}

/**
 * Pictures of the offline maps, in the journey's look, for copies of the site opened from a folder
 * (where the zoomable map can't run). Drawn here because the app's window is what can draw maps.
 */
async function makeMapPictures(): Promise<void> {
  // Asked afresh: the list on screen may be older than a map just downloaded.
  maps.value = await api.get<MapsStatus>('/api/maps')
  const files = maps.value.files
  if (files.length === 0) return
  const site = await api.get<SiteMap>('/api/site/map?edition=Family')
  for (const f of files) {
    preparing.value = f.kind === 'City' ? 'Drawing a picture of the city map…' : 'Drawing a picture of the overview map…'
    const bounds = f.kind === 'Overview' ? tripBounds(site.route) ?? boundsOf(f) : boundsOf(f)
    const shot = await captureMap(f.url, bounds)
    const q = new URLSearchParams({
      kind: f.kind, mapFileId: f.id, theme: theme.value,
      west: String(shot.west), south: String(shot.south), east: String(shot.east), north: String(shot.north),
      width: String(shot.width), height: String(shot.height),
    })
    const res = await fetch(`/api/export/map-picture?${q}`, {
      method: 'PUT', body: shot.jpeg, credentials: 'same-origin', headers: { 'Content-Type': 'image/jpeg' },
    })
    if (!res.ok) throw new Error(`map picture ${res.status}`)
  }
}

async function build() {
  error.value = null
  note.value = null
  // The last build's result stays on screen until a new one starts.
  if (status.value) status.value = { ...status.value, job: { ...status.value.job, status: 'Idle', result: null, error: null } }
  try {
    try {
      await makeMapPictures()
    } catch (e) {
      console.warn('The map picture could not be made:', e)
      // Not fatal: the site still works, with the list of areas instead of a map when opened from a folder.
      note.value = `A picture of the map couldn’t be made, so copies opened from a folder show the list of ${t('places')} without a map.`
    }
    preparing.value = null
    await api.post('/api/export/start', { edition: edition.value, target: target.value })
    status.value = await api.get<ExportStatus>('/api/export')
    schedule()
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    preparing.value = null
  }
}

async function cancel() {
  try {
    await api.post('/api/export/cancel')
    schedule()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function open(b: ExportBuild, site: boolean) {
  try {
    await api.post('/api/export/open', { name: b.name, site })
  } catch (e) {
    error.value = e instanceof UserFacingError ? e : toUserError(e)
  }
}

onMounted(load)
onBeforeUnmount(() => clearTimeout(poll))
</script>

<template>
  <section class="export">
    <header>
      <h1>Share the site</h1>
      <p class="secondary">
        Build a copy of the follower site to put on a website or pass around on a USB stick. Nothing is uploaded:
        the copy is made in the <strong>exports</strong> folder inside your library folder.
      </p>
    </header>

    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong>
      <span>{{ error.whatToDo }}</span>
    </div>

    <fieldset class="choices" :disabled="running">
      <legend>Which edition?</legend>
      <label class="card choice" :class="{ selected: edition === 'Family' }">
        <input v-model="edition" type="radio" name="edition" value="Family" />
        <span class="choice-title">Family edition <FamilyPill /></span>
        <span class="secondary">Everything except Private. Share it only with family: on a website it stays private only if the host asks for a password.</span>
      </label>
      <label class="card choice" :class="{ selected: edition === 'Public' }">
        <input v-model="edition" type="radio" name="edition" value="Public" />
        <span class="choice-title">Public edition</span>
        <span class="secondary">Only what’s marked Public. Names of people who asked not to be shown are left out.</span>
      </label>
    </fieldset>

    <fieldset class="choices" :disabled="running">
      <legend>Where will it live?</legend>
      <label class="card choice" :class="{ selected: target === 'Website' }">
        <input v-model="target" type="radio" name="target" value="Website" />
        <span class="choice-title">On a website</span>
        <span class="secondary">
          Upload the whole folder to a web host (for example Netlify, Cloudflare Pages or GitHub Pages).
          <template v-if="mapMb">Includes the zoomable map ({{ mapMb }} MB).</template>
        </span>
      </label>
      <label class="card choice" :class="{ selected: target === 'Folder' }">
        <input v-model="target" type="radio" name="target" value="Folder" />
        <span class="choice-title">In a folder or on a USB stick</span>
        <span class="secondary">Open it by double-clicking <strong>index.html</strong>. Shows a picture of the map instead of the zoomable one.</span>
      </label>
    </fieldset>

    <div class="actions">
      <button type="button" class="btn btn-primary" :disabled="running || !status" @click="build">Build the {{ edition }} edition</button>
      <span v-if="!cityMap" class="secondary">No offline map yet, so the site will show the list of {{ t('places') }} without a map.</span>
    </div>

    <div v-if="running" class="card progress" role="status" aria-live="polite">
      <strong>{{ preparing ?? job?.message ?? 'Building…' }}</strong>
      <progress :value="preparing ? undefined : percent" max="100" :aria-label="`Building the site: ${percent}%`" />
      <button v-if="!preparing" type="button" class="btn btn-secondary" @click="cancel">Cancel</button>
    </div>

    <p v-if="note" class="card note" role="status">{{ note }}</p>

    <div v-if="job?.status === 'Failed'" class="card problem" role="alert">
      <strong>The site wasn’t built.</strong>
      <span>{{ job.error }}</span>
    </div>
    <p v-else-if="job?.status === 'Cancelled'" class="secondary" role="status">{{ job.message }}</p>

    <div v-if="result" class="card done" role="status">
      <h2>Ready: {{ result.name }}</h2>
      <p class="secondary">{{ size(result.bytes) }} · {{ contents(result) }}</p>
      <p v-if="result.missing" class="secondary">
        {{ result.missing }} photo{{ result.missing === 1 ? '' : 's' }} couldn’t be included because the file is missing from the library folder.
      </p>
      <p v-if="result.target === 'Website'" class="secondary">
        Upload everything in this folder to your web host. To look at it first, open the site below.
      </p>
      <div class="actions">
        <button type="button" class="btn btn-primary" @click="open(result, false)">Open the folder</button>
        <button type="button" class="btn btn-secondary" @click="open(result, true)">Open the site</button>
      </div>
    </div>

    <section v-if="status?.builds.length" class="builds" aria-labelledby="builds-title">
      <h2 id="builds-title">Built before</h2>
      <ul>
        <li v-for="b in status.builds" :key="b.name" class="card build">
          <div>
            <strong>{{ b.edition }} edition</strong>
            <span v-if="lastBuild[b.edition]?.name === b.name" class="latest">latest</span>
            <p class="secondary">{{ when(b.builtAtUtc) }} · {{ b.target === 'Website' ? 'for a website' : 'for a folder' }} · {{ size(b.bytes) }}</p>
            <p class="secondary">{{ contents(b) }}</p>
          </div>
          <div class="actions">
            <button type="button" class="btn btn-secondary" :aria-label="`Open the folder of ${b.name}`" @click="open(b, false)">Open folder</button>
            <button type="button" class="btn btn-secondary" :aria-label="`Open the site in ${b.name}`" @click="open(b, true)">Open site</button>
          </div>
        </li>
      </ul>
    </section>
  </section>
</template>

<style scoped>
.export { display: grid; gap: 24px; max-width: 880px; }
header { display: grid; gap: 8px; }
h1 { margin: 0; }
header p { margin: 0; }
.problem { display: grid; gap: 4px; border-color: var(--accent); }
.choices { border: 0; padding: 0; margin: 0; display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
.choices legend { font: 600 18px/1.3 var(--f-ui); margin-bottom: 10px; padding: 0; }
@media (max-width: 760px) { .choices { grid-template-columns: 1fr; } }
.choice { position: relative; display: grid; gap: 6px; cursor: pointer; border-width: 2px; }
.choice.selected { border-color: var(--accent); }
.choice:focus-within { outline: 3px solid var(--accent); outline-offset: 2px; }
.choice input { position: absolute; opacity: 0; inset: 0; margin: 0; cursor: pointer; }
.choice-title { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; font: 600 18px/1.3 var(--f-ui); }
.actions { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
.progress { display: grid; gap: 10px; justify-items: start; }
.progress progress { width: 100%; height: 12px; accent-color: var(--accent); }
.note { margin: 0; }
.done { display: grid; gap: 8px; }
.done h2, .done p { margin: 0; }
.builds { display: grid; gap: 10px; }
.builds h2 { margin: 0; font: 600 18px/1.3 var(--f-ui); }
.builds ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
.build { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
.build p { margin: 2px 0 0; }
.latest { margin-left: 8px; padding: 2px 8px; border-radius: 999px; background: var(--tint); color: var(--on-tint); font: 600 14px/1.4 var(--f-ui); }
</style>
