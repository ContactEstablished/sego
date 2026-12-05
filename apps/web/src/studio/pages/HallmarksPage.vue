<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { Chapter, Hallmark, HallmarkInput, HallmarkSaved, LetterSummary, MediaItem, Visibility } from '@shared/api/types'
import { useTerms } from '@shared/terms/useTerms'
import MediaPicker from '../components/MediaPicker.vue'
import VisibilityPicker from '../components/VisibilityPicker.vue'
import { pickableHallmarkTypes } from '../people/labels'
import { privacyNotice } from '../letters/hallmarkText'

const { t, template } = useTerms()

const hallmarks = ref<Hallmark[]>([])
const letters = ref<LetterSummary[]>([])
const chapters = ref<Chapter[]>([])
const loading = ref(true)
const error = ref<UserFacingError | null>(null)
const status = ref('')
/** Id of the hallmark being edited, or 'new'. */
const editing = ref<string | null>(null)
const confirmDeleteId = ref<string | null>(null)
const pickerOpen = ref(false)
const draft = reactive({
  type: '', customLabel: '', date: '', title: '', description: '', starred: false,
  visibility: 'Family' as Visibility, chapterId: null as string | null, letterId: null as string | null,
  media: [] as MediaItem[],
})

const types = computed(() => pickableHallmarkTypes(template.value))
const isCustom = computed(() => draft.type === 'custom')
const lettersSorted = computed(() => {
  // The letter from the same week as the date comes first.
  const near = letters.value.filter((l) => draft.date && Math.abs(Date.parse(l.pDayDate) - Date.parse(draft.date)) <= 7 * 864e5)
  return [...near, ...letters.value.filter((l) => !near.includes(l))]
})

async function load() {
  try {
    ;[hallmarks.value, letters.value, chapters.value] = await Promise.all([
      api.get<Hallmark[]>('/api/hallmarks'),
      api.get<LetterSummary[]>('/api/letters'),
      api.get<Chapter[]>('/api/chapters'),
    ])
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    loading.value = false
  }
}

function applyTypeDefaults() {
  const type = types.value.find((x) => x.key === draft.type)
  draft.starred = type?.starredByDefault ?? false
  draft.visibility = (type?.defaultVisibility as Visibility | undefined) ?? 'Family'
}

function startAdd() {
  Object.assign(draft, {
    type: types.value[0]?.key ?? 'custom', customLabel: '', date: new Date().toISOString().slice(0, 10), title: '',
    description: '', chapterId: null, letterId: null, media: [],
  })
  applyTypeDefaults()
  editing.value = 'new'
  status.value = ''
}

function startEdit(h: Hallmark) {
  Object.assign(draft, {
    type: h.type, customLabel: h.customLabel ?? '', date: h.date, title: h.title, description: h.description ?? '',
    starred: h.starred, visibility: h.visibility, chapterId: h.chapterId, letterId: h.letterId, media: [...h.media],
  })
  editing.value = h.id
  status.value = ''
}

function inputFrom(h: Hallmark, change: Partial<HallmarkInput> = {}): HallmarkInput {
  return {
    type: h.type, customLabel: h.customLabel, date: h.date, title: h.title, description: h.description,
    starred: h.starred, visibility: h.visibility, chapterId: h.chapterId, letterId: h.letterId, ...change,
  }
}

async function save() {
  const input: HallmarkInput = {
    type: draft.type, customLabel: isCustom.value ? draft.customLabel || null : null, date: draft.date,
    title: draft.title || null, description: draft.description || null, starred: draft.starred,
    visibility: draft.visibility, chapterId: draft.chapterId, letterId: draft.letterId, media: draft.media.map((m) => m.id),
  }
  try {
    const saved = editing.value === 'new'
      ? await api.post<HallmarkSaved>('/api/hallmarks', input)
      : await api.put<HallmarkSaved>(`/api/hallmarks/${editing.value}`, input)
    status.value = privacyNotice(saved) ?? 'Saved.'
    editing.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function toggleStar(h: Hallmark) {
  try {
    await api.put<HallmarkSaved>(`/api/hallmarks/${h.id}`, inputFrom(h, { starred: !h.starred }))
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function remove(id: string) {
  try {
    await api.del(`/api/hallmarks/${id}`)
    confirmDeleteId.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function addMedia(ids: string[]) {
  const all = await api.get<MediaItem[]>('/api/media')
  for (const m of all.filter((x) => ids.includes(x.id))) if (!draft.media.some((d) => d.id === m.id)) draft.media.push(m)
}

function formatDate(iso: string) {
  return new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })
}
function letterTitle(id: string | null) {
  return letters.value.find((l) => l.id === id)
}

onMounted(load)
</script>

<template>
  <section class="hallmarks">
    <header>
      <h1>{{ t('hallmarks', { capitalize: true }) }}</h1>
      <p class="secondary">The big moments. Starred ones stand out on the timeline and in the highlights.</p>
    </header>

    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong>
      <span>{{ error.whatToDo }}</span>
    </div>
    <p v-if="status" class="card notice" role="status">{{ status }}</p>

    <div v-if="editing !== 'new'">
      <button type="button" class="btn btn-primary" @click="startAdd">Add a {{ t('hallmark') }}</button>
    </div>

    <template v-for="slot in ['new', ...hallmarks.map((h) => h.id)]" :key="slot">
      <form v-if="editing === slot" class="card editor" :aria-label="slot === 'new' ? `New ${t('hallmark')}` : `Edit ${draft.title}`" @submit.prevent="save">
        <div class="row">
          <div class="field">
            <label for="h-type">Kind</label>
            <select id="h-type" v-model="draft.type" class="input" @change="editing === 'new' && applyTypeDefaults()">
              <option v-for="ty in types" :key="ty.key" :value="ty.key">{{ ty.label }}</option>
            </select>
          </div>
          <div v-if="isCustom" class="field grow">
            <label for="h-custom">Name for this kind of moment</label>
            <input id="h-custom" v-model="draft.customLabel" class="input" maxlength="100" placeholder="First snow" />
          </div>
          <div class="field">
            <label for="h-date">Date</label>
            <input id="h-date" v-model="draft.date" type="date" class="input" required />
          </div>
        </div>
        <div class="field">
          <label for="h-title">Title</label>
          <input id="h-title" v-model="draft.title" class="input" maxlength="300" :placeholder="isCustom ? draft.customLabel : types.find((x) => x.key === draft.type)?.label" />
        </div>
        <div class="field">
          <label for="h-desc">What happened</label>
          <textarea id="h-desc" v-model="draft.description" class="input" rows="3" />
        </div>
        <label class="check"><input v-model="draft.starred" type="checkbox" /> Starred</label>
        <VisibilityPicker v-model="draft.visibility" :legend="`Who can see this ${t('hallmark')}`" />
        <div class="row">
          <div class="field grow">
            <label for="h-letter">In which {{ t('entry') }}</label>
            <select id="h-letter" v-model="draft.letterId" class="input">
              <option :value="null">None</option>
              <option v-for="l in lettersSorted" :key="l.id" :value="l.id">Week {{ l.weekNumber }}: {{ l.title }}</option>
            </select>
          </div>
          <div class="field grow">
            <label for="h-chapter">{{ t('chapter', { capitalize: true }) }}</label>
            <select id="h-chapter" v-model="draft.chapterId" class="input">
              <option :value="null">Automatic (by date)</option>
              <option v-for="c in chapters" :key="c.id" :value="c.id">{{ c.name }}</option>
            </select>
          </div>
        </div>
        <section class="photos" aria-labelledby="hp-h">
          <div class="photos-head">
            <h3 id="hp-h">Photos ({{ draft.media.length }})</h3>
            <button type="button" class="btn btn-secondary" @click="pickerOpen = true">Add from library…</button>
          </div>
          <ul class="thumbs">
            <li v-for="m in draft.media" :key="m.id" class="thumb">
              <img v-if="m.hasPreview" :src="`/api/media/${m.id}/thumb`" :alt="m.caption || m.originalFileName" />
              <button type="button" class="icon-btn" :aria-label="`Remove ${m.originalFileName}`" @click="draft.media = draft.media.filter((d) => d.id !== m.id)">✕</button>
            </li>
          </ul>
        </section>
        <div class="actions">
          <button type="submit" class="btn btn-primary">Save</button>
          <button type="button" class="btn btn-secondary" @click="editing = null">Cancel</button>
        </div>
        <MediaPicker :open="pickerOpen" :title="`Photos for this ${t('hallmark')}`" :exclude="draft.media.map((m) => m.id)"
                     @close="pickerOpen = false" @pick="addMedia" />
      </form>
    </template>

    <p v-if="loading" class="secondary">Loading…</p>
    <p v-else-if="hallmarks.length === 0 && editing !== 'new'" class="secondary">
      None yet. You can also select photos in the Inbox and choose <strong>Make a {{ t('hallmark') }}…</strong>
    </p>
    <ol class="list" :aria-label="t('hallmarks', { capitalize: true })">
      <template v-for="h in hallmarks" :key="h.id">
        <li v-if="editing !== h.id" class="card item">
          <button type="button" class="star" :aria-pressed="h.starred" :aria-label="h.starred ? `Unstar ${h.title}` : `Star ${h.title}`" @click="toggleStar(h)">
            {{ h.starred ? '★' : '☆' }}
          </button>
          <div class="info">
            <span class="kind secondary">{{ h.label }} · {{ formatDate(h.date) }}</span>
            <strong class="name">{{ h.title }}</strong>
            <span class="secondary">
              {{ h.media.length }} photo{{ h.media.length === 1 ? '' : 's' }}
              <template v-if="letterTitle(h.letterId)"> · in Week {{ letterTitle(h.letterId)!.weekNumber }}</template>
              <template v-if="h.visibility !== 'Public'"> · {{ h.visibility === 'Family' ? 'Family only' : 'Private' }}</template>
            </span>
          </div>
          <div class="thumbs small">
            <img v-for="m in h.media.slice(0, 4)" :key="m.id" :src="`/api/media/${m.id}/thumb`" alt="" />
          </div>
          <div class="actions">
            <button type="button" class="btn btn-secondary" :aria-label="`Edit ${h.title}`" @click="startEdit(h)">Edit</button>
            <button v-if="confirmDeleteId !== h.id" type="button" class="btn btn-secondary" :aria-label="`Delete ${h.title}`" @click="confirmDeleteId = h.id">Delete</button>
            <button v-else type="button" class="btn btn-primary" @click="remove(h.id)">Yes, delete it</button>
          </div>
        </li>
      </template>
    </ol>
  </section>
</template>

<style scoped>
.hallmarks { display: grid; gap: 18px; max-width: 960px; }
header h1 { margin: 0 0 6px; }
header p { margin: 0; }
.problem { display: grid; gap: 4px; border-color: var(--accent); }
.notice { margin: 0; }
.editor { display: grid; gap: 14px; }
.row { display: flex; gap: 12px; flex-wrap: wrap; }
.grow { flex: 1 1 240px; }
.check { display: inline-flex; align-items: center; gap: 8px; min-height: 44px; font: 600 16px/1.3 var(--f-ui); cursor: pointer; }
.check input { width: 20px; height: 20px; accent-color: var(--accent); }
.photos { display: grid; gap: 8px; }
.photos-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
.photos-head h3 { margin: 0; font: 600 16px/1.3 var(--f-ui); }
.thumbs { list-style: none; margin: 0; padding: 0; display: flex; flex-wrap: wrap; gap: 8px; }
.thumb { position: relative; width: 96px; height: 96px; }
.thumb img { width: 100%; height: 100%; object-fit: cover; border-radius: var(--r-photo); background: var(--tint); }
.thumb .icon-btn { position: absolute; top: 4px; right: 4px; }
.icon-btn {
  width: 44px; height: 44px; border: 0; border-radius: 50%; background: var(--card); color: var(--ink);
  font: 700 15px/1 var(--f-ui); cursor: pointer; box-shadow: 0 1px 4px rgb(0 0 0 / .25);
}
.list { list-style: none; padding: 0; margin: 0; display: grid; gap: 10px; }
.item { display: grid; grid-template-columns: auto 1fr auto auto; align-items: center; gap: 14px; }
.star {
  width: 44px; height: 44px; border: 1.5px solid var(--line); border-radius: 50%; background: transparent; cursor: pointer;
  color: var(--star); font: 400 22px/1 var(--f-ui);
}
.star[aria-pressed='true'] { background: var(--star); color: var(--star-ink); border-color: var(--star); }
.star:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.info { display: grid; gap: 2px; }
.kind { font-size: 13px; text-transform: uppercase; letter-spacing: .06em; }
.name { font: 600 18px/1.3 var(--f-ui); }
.thumbs.small { display: flex; gap: 4px; }
.thumbs.small img { width: 48px; height: 48px; object-fit: cover; border-radius: 6px; }
.actions { display: flex; gap: 8px; flex-wrap: wrap; }
@media (max-width: 800px) { .item { grid-template-columns: auto 1fr; } .thumbs.small { display: none; } }
</style>
