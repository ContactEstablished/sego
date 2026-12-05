<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { Area, Chapter, ChapterInput, ChapterPersonRole, MapsStatus, Person, Place } from '@shared/api/types'
import { useTerms } from '@shared/terms/useTerms'
import { CHAPTER_KINDS, CHAPTER_PERSON_ROLES, chapterKindLabel, chapterPersonRoleLabel } from '../people/labels'
import AreaMapEditor from '../areas/AreaMapEditor.vue'
import MapDownloadPanel from '../components/MapDownloadPanel.vue'
import PlacePicker from '../components/PlacePicker.vue'

const { t, template } = useTerms()

const chapters = ref<Chapter[]>([])
const people = ref<Person[]>([])
const areas = ref<Area[]>([])
const maps = ref<MapsStatus | null>(null)
const changingMap = ref(false)
const loading = ref(true)
const error = ref<UserFacingError | null>(null)
/** Id of the chapter being edited, or 'new' for the add form. */
const editing = ref<string | null>(null)
const confirmDeleteId = ref<string | null>(null)
const draft = reactive<ChapterInput>({
  kind: 'Transfer', number: null, name: '', startDate: '', endDate: null, notes: null, people: [],
  areaId: null, placeName: null, placeLat: null, placeLon: null,
})

const peopleById = computed(() => new Map(people.value.map((p) => [p.id, p])))
const areasById = computed(() => new Map(areas.value.map((a) => [a.id, a])))
const cityFile = computed(() => maps.value?.files.find((f) => f.kind === 'City') ?? null)

async function load() {
  try {
    ;[chapters.value, people.value, areas.value, maps.value] = await Promise.all([
      api.get<Chapter[]>('/api/chapters'),
      api.get<Person[]>('/api/people'),
      api.get<Area[]>('/api/areas'),
      api.get<MapsStatus>('/api/maps'),
    ])
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    loading.value = false
  }
}

function fill(src: Partial<ChapterInput> & Pick<ChapterInput, 'people'>) {
  Object.assign(draft, { areaId: null, placeName: null, placeLat: null, placeLon: null, ...src, people: src.people.map((p) => ({ ...p })) })
}

function pickPlace(p: Place) {
  draft.placeName = p.name
  draft.placeLat = p.lat
  draft.placeLon = p.lon
}

function clearPlace() {
  draft.placeName = null
  draft.placeLat = null
  draft.placeLon = null
}

async function onMapDownloaded() {
  changingMap.value = false
  await load()
}

async function startAdd() {
  try {
    fill(await api.get<ChapterInput>('/api/chapters/next'))
    editing.value = 'new'
    confirmDeleteId.value = null
  } catch (e) {
    error.value = toUserError(e)
  }
}

function startEdit(c: Chapter) {
  fill(c)
  editing.value = c.id
  confirmDeleteId.value = null
}

function hasPerson(id: string) {
  return draft.people.some((p) => p.personId === id)
}

function togglePerson(id: string, on: boolean) {
  if (on && !hasPerson(id)) draft.people.push({ personId: id, role: 'Companion' })
  if (!on) draft.people = draft.people.filter((p) => p.personId !== id)
}

function setRole(id: string, role: ChapterPersonRole) {
  const p = draft.people.find((x) => x.personId === id)
  if (p) p.role = role
}

async function save() {
  const body = { ...draft, endDate: draft.endDate || null, notes: draft.notes || null }
  try {
    if (editing.value === 'new') await api.post<Chapter>('/api/chapters', body)
    else await api.put<Chapter>(`/api/chapters/${editing.value}`, body)
    editing.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function remove(id: string) {
  try {
    await api.del(`/api/chapters/${id}`)
    confirmDeleteId.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

function formatDate(iso: string | null): string {
  if (!iso) return '…'
  return new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })
}

function companions(c: Chapter): string {
  return c.people
    .map((p) => {
      const person = peopleById.value.get(p.personId)
      if (!person) return null
      return p.role === 'Companion' ? person.displayName : `${person.displayName} (${chapterPersonRoleLabel(template.value, p.role).toLowerCase()})`
    })
    .filter(Boolean)
    .join(', ')
}

onMounted(load)
</script>

<template>
  <section class="chapters">
    <header>
      <h1>{{ t('places', { capitalize: true }) }} &amp; {{ t('chapters') }}</h1>
      <p class="secondary">
        Draw each {{ t('place') }} on the map, then pick it for the {{ t('chapters') }} spent there. Photos without a
        location go to the {{ t('place') }} served on the day they were taken.
      </p>
    </header>

    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong>
      <span>{{ error.whatToDo }}</span>
    </div>

    <section class="map-section" aria-labelledby="map-heading">
      <div class="section-head">
        <h2 id="map-heading">Map</h2>
        <button v-if="cityFile && !changingMap" type="button" class="btn btn-secondary" @click="changingMap = true">Change the map area</button>
      </div>
      <div v-if="!loading && (!cityFile || changingMap)" class="card download">
        <p v-if="!cityFile" class="secondary">
          Download the offline map of the city first. It's a one-time download; after that the map works without the internet.
        </p>
        <MapDownloadPanel @done="onMapDownloaded" />
        <button v-if="changingMap" type="button" class="btn btn-secondary" @click="changingMap = false">Close</button>
      </div>
      <AreaMapEditor v-if="cityFile && !changingMap" :areas="areas" :chapters="chapters" :city-file="cityFile" @changed="load" />
    </section>

    <div class="section-head">
      <h2>{{ t('chapters', { capitalize: true }) }}</h2>
      <button v-if="editing !== 'new'" type="button" class="btn btn-primary" @click="startAdd">Add {{ t('chapter') }}</button>
    </div>

    <!-- One editor, shown in place of the row being edited (or at the top when adding). -->
    <template v-for="slot in ['new', ...chapters.map((c) => c.id)]" :key="slot">
      <form v-if="editing === slot" class="card editor" :aria-label="slot === 'new' ? `New ${t('chapter')}` : `Edit ${draft.name}`" @submit.prevent="save">
        <div class="row">
          <div class="field">
            <label for="ch-kind">Kind</label>
            <select id="ch-kind" v-model="draft.kind" class="input">
              <option v-for="k in CHAPTER_KINDS" :key="k" :value="k">{{ chapterKindLabel(template, k) }}</option>
            </select>
          </div>
          <div class="field grow">
            <label for="ch-name">Name</label>
            <input id="ch-name" v-model="draft.name" class="input" maxlength="200" />
          </div>
        </div>
        <div class="row">
          <div class="field">
            <label for="ch-start">Start date</label>
            <input id="ch-start" v-model="draft.startDate" type="date" class="input" required />
          </div>
          <div class="field">
            <label for="ch-end">End date</label>
            <input id="ch-end" v-model="draft.endDate" type="date" class="input" />
          </div>
        </div>

        <div class="row">
          <div class="field grow">
            <label for="ch-area">{{ t('place', { capitalize: true }) }} on the map</label>
            <select id="ch-area" v-model="draft.areaId" class="input">
              <option :value="null">None</option>
              <option v-for="a in areas" :key="a.id" :value="a.id">{{ a.name }}</option>
            </select>
            <span class="hint">{{ areas.length ? '' : `Draw ${t('places')} on the map above to pick one here.` }}</span>
          </div>
          <div class="field grow">
            <PlacePicker
              id="ch-place"
              label="Or a town outside the map"
              hint="For time spent elsewhere, like the training centre. Shown on the whole-journey map."
              :current="draft.placeName"
              @pick="pickPlace"
            />
            <button v-if="draft.placeName" type="button" class="btn btn-secondary" @click="clearPlace">Remove {{ draft.placeName }}</button>
          </div>
        </div>

        <fieldset class="who">
          <legend>Who was there</legend>
          <p v-if="people.length === 0" class="secondary">
            Add {{ t('companion') }}s on the <RouterLink to="/people">People &amp; privacy</RouterLink> page first.
          </p>
          <div v-for="p in people" :key="p.id" class="who-row">
            <label class="check">
              <input type="checkbox" :checked="hasPerson(p.id)" @change="togglePerson(p.id, ($event.target as HTMLInputElement).checked)" />
              {{ p.displayName }}
            </label>
            <select v-if="hasPerson(p.id)" class="input small" :aria-label="`${p.displayName}'s role`"
                    :value="draft.people.find((x) => x.personId === p.id)?.role"
                    @change="setRole(p.id, ($event.target as HTMLSelectElement).value as ChapterPersonRole)">
              <option v-for="r in CHAPTER_PERSON_ROLES" :key="r" :value="r">{{ chapterPersonRoleLabel(template, r) }}</option>
            </select>
          </div>
        </fieldset>

        <div class="field">
          <label for="ch-notes">Notes</label>
          <textarea id="ch-notes" v-model="draft.notes" class="input" rows="2" />
        </div>

        <div class="actions">
          <button type="submit" class="btn btn-primary">Save</button>
          <button type="button" class="btn btn-secondary" @click="editing = null">Cancel</button>
        </div>
      </form>
    </template>

    <p v-if="loading" class="secondary">Loading…</p>
    <ol v-else class="list" :aria-label="t('chapters', { capitalize: true })">
      <template v-for="c in chapters" :key="c.id">
        <li v-if="editing !== c.id" class="card chapter">
          <div class="info">
            <span class="kind secondary">{{ chapterKindLabel(template, c.kind) }}</span>
            <strong class="name">{{ c.name }}</strong>
            <span class="secondary">{{ formatDate(c.startDate) }} – {{ formatDate(c.endDate) }}</span>
            <span v-if="c.people.length" class="secondary">With {{ companions(c) }}</span>
            <span v-if="c.areaId && areasById.get(c.areaId)" class="secondary">
              <span class="dot" :style="{ background: areasById.get(c.areaId)!.color }" aria-hidden="true" />
              {{ areasById.get(c.areaId)!.name }}
            </span>
            <span v-else-if="c.placeName" class="secondary">In {{ c.placeName }}</span>
          </div>
          <div class="actions">
            <button type="button" class="btn btn-secondary" :aria-label="`Edit ${c.name}`" @click="startEdit(c)">Edit</button>
            <button v-if="confirmDeleteId !== c.id" type="button" class="btn btn-secondary" :aria-label="`Delete ${c.name}`" @click="confirmDeleteId = c.id">Delete</button>
            <button v-else type="button" class="btn btn-primary" @click="remove(c.id)">Yes, delete {{ c.name }}</button>
          </div>
        </li>
      </template>
    </ol>
  </section>
</template>

<style scoped>
.chapters { display: grid; gap: 18px; max-width: 1200px; }
.section-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
.section-head h2 { margin: 0; font: 600 20px/1.3 var(--f-ui); }
.map-section { display: grid; gap: 12px; }
.download { display: grid; gap: 12px; max-width: 640px; }
.download p { margin: 0; }
.dot { display: inline-block; width: 10px; height: 10px; border-radius: 50%; margin-right: 4px; }
header h1 { margin: 0 0 6px; }
header p { margin: 0; max-width: 70ch; }
.problem { display: grid; gap: 4px; border-color: var(--accent); }
.editor { display: grid; gap: 14px; }
.row { display: flex; gap: 12px; flex-wrap: wrap; }
.grow { flex: 1 1 260px; }
.who { border: 0; padding: 0; margin: 0; display: grid; gap: 4px; }
.who legend { font: 600 16px/1.3 var(--f-ui); margin-bottom: 6px; }
.who p { margin: 0; }
.who-row { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
.check { display: inline-flex; align-items: center; gap: 8px; min-height: 44px; font: 500 16px/1.3 var(--f-ui); cursor: pointer; }
.check input { width: 20px; height: 20px; accent-color: var(--accent); }
.small { width: auto; min-width: 160px; }
.list { list-style: none; padding: 0; margin: 0; display: grid; gap: 10px; }
.chapter { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
.info { display: grid; gap: 2px; }
.kind { font-size: 13px; text-transform: uppercase; letter-spacing: .06em; }
.name { font: 600 18px/1.3 var(--f-ui); }
.actions { display: flex; gap: 8px; flex-wrap: wrap; }
</style>
