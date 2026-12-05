<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { api, toUserError, UserFacingError } from '@shared/api/client'
import type { Area, Coverage, HallmarkSaved, Letter, LetterSummary, MediaItem, MediaUpdate, Visibility } from '@shared/api/types'
import { useJobs } from '@shared/composables/useJobs'
import { isDesktop, onDesktopDrop, pickFiles } from '@shared/composables/useDesktop'
import { useTerms } from '@shared/terms/useTerms'
import { useLibraryStore } from '../libraryStore'
import { applyClick, prune, type SelectionState } from '../inbox/selection'
import { formatRange, groupByWeek } from '../inbox/groupByWeek'
import { pickableHallmarkTypes } from '../people/labels'
import { privacyNotice } from '../letters/hallmarkText'

const { t, template } = useTerms()
const library = useLibraryStore()

const PICK_EXTENSIONS = ['jpg', 'jpeg', 'png', 'heic', 'heif', 'webp', 'gif', 'tif', 'tiff', 'mp4', 'mov', 'm4v', 'm4a', 'mp3', 'wav']
const VISIBILITY: { value: Visibility; label: string; hint: string }[] = [
  { value: 'Public', label: 'Public', hint: 'Anyone with the site link' },
  { value: 'Family', label: 'Family', hint: 'Family edition only' },
  { value: 'Private', label: 'Private', hint: 'Never exported' },
]

const items = ref<MediaItem[]>([])
const loading = ref(true)
const error = ref<UserFacingError | null>(null)
const showHidden = ref(false)
const selection = ref<SelectionState>({ selected: new Set(), anchor: null })
const dropping = ref(false)
const busy = ref(false)
const captionDraft = ref('')
const fileInput = ref<HTMLInputElement | null>(null)

const { active, latest, cancel } = useJobs(() => void load())

const groups = computed(() => groupByWeek(items.value, library.status?.journey?.startDate ?? null))
const order = computed(() => groups.value.flatMap((g) => g.items.map((i) => i.id)))
const selectedItems = computed(() => items.value.filter((i) => selection.value.selected.has(i.id)))
const single = computed(() => (selectedItems.value.length === 1 ? selectedItems.value[0]! : null))
const allStarred = computed(() => selectedItems.value.length > 0 && selectedItems.value.every((i) => i.starred))
const allHidden = computed(() => selectedItems.value.length > 0 && selectedItems.value.every((i) => i.hidden))
const sharedVisibility = computed<Visibility | null>(() => {
  const v = new Set(selectedItems.value.map((i) => i.visibility))
  return v.size === 1 ? [...v][0]! : null
})
const inboxPath = computed(() => {
  const root = library.status?.path
  if (!root) return 'inbox'
  return `${root}${root.includes('\\') ? '\\' : '/'}inbox`
})
const recentFinished = computed(() => {
  const job = latest.value
  if (!job || job.status === 'Running' || job.status === 'Queued' || !job.finishedAt) return null
  return Date.now() - Date.parse(job.finishedAt) < 10 * 60 * 1000 ? job : null
})

watch(single, (item) => { captionDraft.value = item?.caption ?? '' })

const coverage = ref<Coverage | null>(null)

async function load() {
  try {
    ;[items.value, coverage.value] = await Promise.all([
      api.get<MediaItem[]>(`/api/media${showHidden.value ? '?includeHidden=true' : ''}`),
      api.get<Coverage>('/api/media/coverage'),
    ])
    selection.value = prune(order.value, selection.value)
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    loading.value = false
  }
}

watch(showHidden, () => void load())

function onTileClick(id: string, e: MouseEvent | KeyboardEvent) {
  selection.value = applyClick(order.value, selection.value, id, { shift: e.shiftKey, toggle: e.ctrlKey || e.metaKey })
}

function clearSelection() {
  selection.value = { selected: new Set(), anchor: null }
}

async function update(change: Omit<MediaUpdate, 'ids'>) {
  if (selection.value.selected.size === 0) return
  busy.value = true
  try {
    const updated = await api.patch<MediaItem[]>('/api/media', { ids: [...selection.value.selected], ...change })
    const byId = new Map(updated.map((m) => [m.id, m]))
    items.value = items.value
      .map((m) => byId.get(m.id) ?? m)
      .filter((m) => showHidden.value || !m.hidden)
    selection.value = prune(order.value, selection.value)
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    busy.value = false
  }
}

async function saveCaption() {
  if (!single.value || (single.value.caption ?? '') === captionDraft.value.trim()) return
  await update({ caption: captionDraft.value })
}

// "Make a hallmark…" and "Add to letter…" for the current selection.
const action = ref<'hallmark' | 'letter' | 'place' | null>(null)
const areas = ref<Area[]>([])
const areaChoice = ref<string>('')
const notice = ref('')
const hallmarkTypes = computed(() => pickableHallmarkTypes(template.value))
const hallmarkDraft = ref({ type: '', title: '', date: '' })
const letters = ref<LetterSummary[]>([])
const letterChoice = ref<string>('')
/** Journey week of the earliest selected photo, and its local date. */
const selectionWeek = computed(() => {
  const dated = selectedItems.value.filter((i) => i.takenAtLocal).sort((a, b) => a.takenAtLocal!.localeCompare(b.takenAtLocal!))
  return dated[0] ? { week: dated[0].week, date: dated[0].takenAtLocal!.slice(0, 10) } : null
})
const suggestedLetters = computed(() => letters.value.filter((l) => l.weekNumber === selectionWeek.value?.week))

watch(() => selection.value.selected.size, () => { action.value = null })

async function openAction(kind: 'hallmark' | 'letter' | 'place') {
  notice.value = ''
  action.value = action.value === kind ? null : kind
  if (kind === 'place') {
    try {
      areas.value = await api.get<Area[]>('/api/areas')
      areaChoice.value = areas.value[0]?.id ?? 'auto'
    } catch (e) {
      error.value = toUserError(e)
    }
    return
  }
  if (kind === 'hallmark') {
    hallmarkDraft.value = { type: hallmarkTypes.value[0]?.key ?? 'custom', title: '', date: selectionWeek.value?.date ?? new Date().toISOString().slice(0, 10) }
  }
  // Both need the letters: a new hallmark links to the letter from the same week.
  try {
    letters.value = await api.get<LetterSummary[]>('/api/letters')
    letterChoice.value = suggestedLetters.value[0]?.id ?? letters.value[0]?.id ?? 'new'
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function makeHallmark() {
  busy.value = true
  try {
    const d = hallmarkDraft.value
    const custom = d.type === 'custom'
    const saved = await api.post<HallmarkSaved>('/api/hallmarks', {
      type: d.type, customLabel: custom ? d.title || null : null, date: d.date, title: d.title || null,
      description: null, chapterId: null, letterId: suggestedLetters.value[0]?.id ?? null, media: [...selection.value.selected],
    })
    notice.value = privacyNotice(saved) ?? `Added “${saved.hallmark.title}”.`
    action.value = null
    error.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    busy.value = false
  }
}

async function addToLetter() {
  busy.value = true
  try {
    const ids = [...selection.value.selected]
    let letter: Letter
    if (letterChoice.value === 'new') {
      const date = selectionWeek.value?.date ?? new Date().toISOString().slice(0, 10)
      letter = await api.post<Letter>('/api/letters', { title: null, pDayDate: date, weekNumber: null, chapterId: null, bodyMarkdown: '', visibility: 'Family', media: ids })
    } else {
      letter = await api.post<Letter>(`/api/letters/${letterChoice.value}/media`, { ids })
    }
    notice.value = `Added to “${letter.title}”.`
    action.value = null
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    busy.value = false
  }
}

/** "Place in area…": the author's choice beats placement by date; "auto" goes back to it. */
async function placeInArea() {
  busy.value = true
  try {
    const areaId = areaChoice.value === 'auto' ? null : areaChoice.value
    coverage.value = await api.post<Coverage>('/api/media/place', { ids: [...selection.value.selected], areaId })
    const name = areas.value.find((a) => a.id === areaId)?.name
    notice.value = name ? `Placed in ${name}. Photos with their own GPS location keep it.` : 'Placed by date again.'
    action.value = null
    error.value = null
    await load()
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    busy.value = false
  }
}

function locationText(m: MediaItem): string {
  switch (m.locationSource) {
    case 'Exif':
    case 'Takeout':
    case 'Track':
      return 'Location from the camera.'
    case 'AreaByDate':
      return `Placed in the ${t('place')} served that day (approximate).`
    case 'Manual':
      return 'Placed by you.'
    default:
      return `No location yet. Use “Place in ${t('place')}…”, or set the ${t('place')} for that ${t('chapter')} on ${t('places', { capitalize: true })} & ${t('chapters')}.`
  }
}

async function importPaths(paths: string[]) {
  if (paths.length === 0) return
  try {
    await api.post('/api/import/paths', { paths })
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function uploadFiles(files: FileList | File[]) {
  const list = [...files]
  if (list.length === 0) return
  const form = new FormData()
  for (const f of list) form.append('files', f, f.name)
  try {
    const result = await api.upload<{ saved: number; skipped: string[] }>('/api/import/upload', form)
    error.value = result.skipped.length
      ? new UserFacingError(
          `${result.skipped.length} file(s) were skipped: ${result.skipped.join(', ')}.`,
          'Only photos, videos and audio files can be added.',
        )
      : null
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function addPhotos() {
  if (isDesktop()) {
    await importPaths(await pickFiles('Add photos and videos', PICK_EXTENSIONS))
  } else {
    fileInput.value?.click()
  }
}

async function openInbox() {
  try {
    await api.post('/api/library/reveal', { what: 'inbox' })
  } catch (e) {
    error.value = toUserError(e)
  }
}

// Browser-mode drag and drop (inside the desktop window, onDesktopDrop handles it instead).
function onDragOver(e: DragEvent) {
  if (isDesktop() || !e.dataTransfer?.types.includes('Files')) return
  e.preventDefault()
  dropping.value = true
}
function onDragLeave(e: DragEvent) {
  if (e.relatedTarget === null) dropping.value = false
}
function onDrop(e: DragEvent) {
  if (isDesktop()) return
  e.preventDefault()
  dropping.value = false
  if (e.dataTransfer?.files.length) void uploadFiles(e.dataTransfer.files)
}

function onKey(e: KeyboardEvent) {
  if (e.key === 'Escape') clearSelection()
}

let stopDesktopDrop: (() => void) | null = null
onMounted(async () => {
  window.addEventListener('dragover', onDragOver)
  window.addEventListener('dragleave', onDragLeave)
  window.addEventListener('drop', onDrop)
  window.addEventListener('keydown', onKey)
  if (!library.status) await library.refresh()
  await load()
  stopDesktopDrop = await onDesktopDrop((state, paths) => {
    dropping.value = state === 'over'
    if (state === 'drop') void importPaths(paths)
  })
})
onBeforeUnmount(() => {
  window.removeEventListener('dragover', onDragOver)
  window.removeEventListener('dragleave', onDragLeave)
  window.removeEventListener('drop', onDrop)
  window.removeEventListener('keydown', onKey)
  stopDesktopDrop?.()
})

function weekTitle(week: number | null, from: string | null, to: string | null): string {
  if (week === null) return 'No date'
  if (week < 1) return `Before the ${t('journey')}`
  return from && to ? `Week ${week} · ${formatRange(from, to)}` : `Week ${week}`
}

function tileLabel(m: MediaItem): string {
  const parts = [m.originalFileName]
  if (m.takenAtLocal) parts.push(new Date(m.takenAtLocal).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' }))
  if (m.starred) parts.push('starred')
  parts.push(m.visibility === 'Family' ? 'family only' : m.visibility.toLowerCase())
  if (m.hidden) parts.push('hidden')
  return parts.join(', ')
}
</script>

<template>
  <section class="inbox" :class="{ dropping }">
    <header class="head">
      <div>
        <h1>Inbox</h1>
        <p class="secondary path" :title="library.status?.path ?? ''">{{ library.status?.path }}</p>
      </div>
      <div class="head-actions">
        <button type="button" class="btn btn-secondary" @click="openInbox">Open inbox folder</button>
        <button type="button" class="btn btn-primary" @click="addPhotos">Add photos…</button>
        <input ref="fileInput" class="sr-only" type="file" multiple tabindex="-1" aria-hidden="true"
               :accept="PICK_EXTENSIONS.map((e) => '.' + e).join(',')"
               @change="uploadFiles(($event.target as HTMLInputElement).files ?? []); ($event.target as HTMLInputElement).value = ''" />
      </div>
    </header>

    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong>
      <span>{{ error.whatToDo }}</span>
    </div>

    <p v-if="notice" class="card notice" role="status">{{ notice }}</p>

    <section v-if="active" class="card progress" aria-live="polite">
      <div class="progress-row">
        <strong>Importing {{ active.done }} of {{ active.total }}…</strong>
        <button type="button" class="btn btn-secondary" @click="cancel(active.id)">Stop</button>
      </div>
      <progress :value="active.done" :max="Math.max(active.total, 1)" :aria-label="`Imported ${active.done} of ${active.total}`" />
    </section>
    <section v-else-if="recentFinished" class="card progress" aria-live="polite">
      <strong>{{ recentFinished.error ?? recentFinished.summary }}</strong>
      <details v-if="recentFinished.problemFiles.length">
        <summary>What couldn't be imported</summary>
        <ul>
          <li v-for="p in recentFinished.problemFiles" :key="p.file">{{ p.message }}</li>
        </ul>
      </details>
    </section>

    <div class="layout">
      <section class="grid-area" aria-label="Photos and videos">
        <div class="toolbar">
          <span class="secondary">{{ items.length }} item{{ items.length === 1 ? '' : 's' }}</span>
          <label class="check"><input v-model="showHidden" type="checkbox" /> Show hidden</label>
        </div>
        <p v-if="coverage && items.length" class="secondary coverage">
          Location: {{ coverage.exact }} from the camera · {{ coverage.byArea + coverage.manual }} placed by {{ t('place') }}
          · <strong>{{ coverage.needsReview }} not placed yet</strong>
        </p>

        <p v-if="loading" class="secondary">Loading…</p>
        <div v-else-if="items.length === 0" class="card empty">
          <h2>Nothing here yet</h2>
          <p>Drag photos or videos onto this window, use <strong>Add photos…</strong>, or copy them into your inbox folder:</p>
          <p class="mono">{{ inboxPath }}</p>
          <p class="secondary">The originals are copied into your library and never changed.</p>
        </div>

        <section v-for="g in groups" :key="g.key" class="week" :aria-label="weekTitle(g.week, g.from, g.to)">
          <h2 class="week-title">{{ weekTitle(g.week, g.from, g.to) }} <span class="secondary">· {{ g.items.length }}</span></h2>
          <div class="tiles">
            <button v-for="m in g.items" :key="m.id" type="button" class="tile"
                    :class="{ selected: selection.selected.has(m.id), hidden: m.hidden }"
                    :aria-pressed="selection.selected.has(m.id)" :aria-label="tileLabel(m)"
                    @click="onTileClick(m.id, $event)">
              <img v-if="m.hasPreview" :src="`/api/media/${m.id}/thumb`" alt="" loading="lazy" decoding="async" />
              <span v-else class="ph">{{ m.kind }}</span>
              <span v-if="m.starred" class="badge star" aria-hidden="true">★</span>
              <span v-if="m.visibility !== 'Family'" class="badge vis" aria-hidden="true">{{ m.visibility }}</span>
            </button>
          </div>
        </section>
      </section>

      <aside class="side" aria-label="Selected items">
        <section class="card side-card">
          <h2 class="side-title">
            {{ selection.selected.size === 0 ? 'Nothing selected' : `${selection.selected.size} selected` }}
          </h2>
          <p v-if="selection.selected.size === 0" class="secondary">
            Click a photo to select it. Shift-click selects a range; Ctrl-click (⌘-click on Mac) adds one at a time.
          </p>
          <template v-else>
            <button type="button" class="btn btn-secondary wide" :aria-pressed="allStarred" :disabled="busy"
                    @click="update({ starred: !allStarred })">
              <span class="star-ink" aria-hidden="true">★</span> {{ allStarred ? 'Unstar' : 'Star' }}
            </button>

            <fieldset class="vis-group">
              <legend>Who can see {{ selection.selected.size === 1 ? 'it' : 'them' }}</legend>
              <div role="radiogroup" class="vis-options">
                <button v-for="v in VISIBILITY" :key="v.value" type="button" role="radio" class="vis-option"
                        :aria-checked="sharedVisibility === v.value" :disabled="busy" :title="v.hint"
                        @click="update({ visibility: v.value })">
                  {{ v.label }}
                </button>
              </div>
              <p class="secondary small">{{ VISIBILITY.find((v) => v.value === sharedVisibility)?.hint ?? 'Mixed' }}</p>
            </fieldset>

            <div v-if="single" class="field">
              <label for="caption">Caption</label>
              <textarea id="caption" v-model="captionDraft" class="input" rows="3" maxlength="2000" @blur="saveCaption" />
              <span class="hint">{{ single.originalFileName }}</span>
              <span class="hint">{{ locationText(single) }}</span>
            </div>

            <div class="row">
              <button type="button" class="btn btn-secondary wide" :aria-expanded="action === 'hallmark'" @click="openAction('hallmark')">
                Make a {{ t('hallmark') }}…
              </button>
              <button type="button" class="btn btn-secondary wide" :aria-expanded="action === 'letter'" @click="openAction('letter')">
                Add to {{ t('entry') }}…
              </button>
              <button type="button" class="btn btn-secondary wide" :aria-expanded="action === 'place'" @click="openAction('place')">
                Place in {{ t('place') }}…
              </button>
            </div>

            <form v-if="action === 'place'" class="sub" :aria-label="`Place in ${t('place')}`" @submit.prevent="placeInArea">
              <div class="field">
                <label for="place-area">Which {{ t('place') }}</label>
                <select id="place-area" v-model="areaChoice" class="input">
                  <option v-for="a in areas" :key="a.id" :value="a.id">{{ a.name }}</option>
                  <option value="auto">Automatic: the {{ t('place') }} served that day</option>
                </select>
                <span v-if="areas.length === 0" class="hint">
                  Draw {{ t('places') }} on the <RouterLink to="/areas">{{ t('places', { capitalize: true }) }} &amp; {{ t('chapters') }}</RouterLink> page first.
                </span>
              </div>
              <button type="submit" class="btn btn-primary wide" :disabled="busy">Place</button>
            </form>

            <form v-if="action === 'hallmark'" class="sub" :aria-label="`Make a ${t('hallmark')}`" @submit.prevent="makeHallmark">
              <div class="field">
                <label for="mk-type">Kind</label>
                <select id="mk-type" v-model="hallmarkDraft.type" class="input">
                  <option v-for="ty in hallmarkTypes" :key="ty.key" :value="ty.key">{{ ty.label }}</option>
                </select>
              </div>
              <div class="field">
                <label for="mk-title">{{ hallmarkDraft.type === 'custom' ? 'Name' : 'Title (optional)' }}</label>
                <input id="mk-title" v-model="hallmarkDraft.title" class="input" maxlength="300" />
              </div>
              <div class="field">
                <label for="mk-date">Date</label>
                <input id="mk-date" v-model="hallmarkDraft.date" type="date" class="input" required />
              </div>
              <button type="submit" class="btn btn-primary wide" :disabled="busy">Create</button>
            </form>

            <form v-if="action === 'letter'" class="sub" :aria-label="`Add to ${t('entry')}`" @submit.prevent="addToLetter">
              <div class="field">
                <label for="add-letter">Which {{ t('entry') }}</label>
                <select id="add-letter" v-model="letterChoice" class="input">
                  <option v-for="l in suggestedLetters" :key="l.id" :value="l.id">Week {{ l.weekNumber }}: {{ l.title }} (same week)</option>
                  <option value="new">A new {{ t('entry') }}{{ selectionWeek?.week ? ` for week ${selectionWeek.week}` : '' }}</option>
                  <option v-for="l in letters.filter((x) => !suggestedLetters.includes(x))" :key="l.id" :value="l.id">Week {{ l.weekNumber }}: {{ l.title }}</option>
                </select>
              </div>
              <button type="submit" class="btn btn-primary wide" :disabled="busy">Add</button>
            </form>

            <div class="row">
              <button type="button" class="btn btn-secondary" :disabled="busy" @click="update({ hidden: !allHidden })">
                {{ allHidden ? 'Show again' : 'Hide' }}
              </button>
              <button type="button" class="btn btn-secondary" @click="clearSelection">Clear</button>
            </div>
          </template>
        </section>
      </aside>
    </div>

    <div v-if="dropping" class="drop-overlay" aria-hidden="true">
      <div class="drop-card">Drop to add to your library</div>
    </div>
  </section>
</template>

<style scoped>
.inbox { display: grid; gap: 18px; position: relative; }
.head { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; flex-wrap: wrap; }
.head h1 { margin: 0; }
.path { margin: 4px 0 0; max-width: 60ch; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.head-actions { display: flex; gap: 10px; }
.problem { display: grid; gap: 4px; border-color: var(--accent); }
.progress { display: grid; gap: 10px; }
.progress-row { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
progress { width: 100%; height: 10px; accent-color: var(--accent); }
.layout { display: grid; grid-template-columns: minmax(0, 1fr) 300px; gap: 24px; align-items: start; }
.toolbar { display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px; }
.check { display: inline-flex; align-items: center; gap: 8px; min-height: 44px; font: 500 15px/1.3 var(--f-ui); cursor: pointer; }
.check input { width: 20px; height: 20px; accent-color: var(--accent); }
.empty { display: grid; gap: 8px; }
.empty h2, .empty p { margin: 0; }
.mono { font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; font-size: 14px; word-break: break-all; }
.week { margin-top: 18px; }
.week-title { font: 600 18px/1.3 var(--f-ui); margin: 0 0 10px; color: var(--ink); }
.tiles { display: grid; grid-template-columns: repeat(auto-fill, minmax(132px, 1fr)); gap: 8px; }
.tile {
  position: relative; aspect-ratio: 1; padding: 0; border: 3px solid transparent; border-radius: var(--r-photo);
  background: var(--tint); overflow: hidden; cursor: pointer; min-height: 44px;
}
.tile img { width: 100%; height: 100%; object-fit: cover; display: block; }
.tile:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.tile.selected { border-color: var(--accent); box-shadow: 0 0 0 2px var(--on-accent) inset; }
.tile.hidden img, .tile.hidden .ph { opacity: .4; }
.ph { display: grid; place-items: center; height: 100%; font: 600 14px/1 var(--f-ui); color: var(--ink-2); }
.badge { position: absolute; font: 700 12px/1 var(--f-ui); padding: 4px 6px; border-radius: 999px; }
.badge.star { top: 6px; right: 6px; background: var(--star); color: var(--star-ink); }
.badge.vis { bottom: 6px; left: 6px; background: var(--card); color: var(--ink); }
.side { position: sticky; top: 16px; }
.side-card { display: grid; gap: 14px; }
.side-title { margin: 0; font: 600 18px/1.3 var(--f-ui); }
.side-card p { margin: 0; }
.wide { width: 100%; justify-content: center; }
.star-ink { color: var(--star); }
.vis-group { border: 0; padding: 0; margin: 0; display: grid; gap: 8px; }
.vis-group legend { font: 600 16px/1.3 var(--f-ui); margin-bottom: 8px; }
.vis-options { display: grid; grid-template-columns: repeat(3, 1fr); gap: 6px; }
.vis-option {
  min-height: 44px; border: 1.5px solid var(--line); border-radius: var(--r-btn); background: transparent;
  color: var(--ink); font: 600 14px/1 var(--f-ui); cursor: pointer;
}
.vis-option[aria-checked='true'] { background: var(--accent); color: var(--on-accent); border-color: var(--accent); }
.small { font-size: 14px; }
.row { display: flex; gap: 8px; flex-wrap: wrap; }
.sub { display: grid; gap: 10px; padding: 12px; border: 1.5px solid var(--line); border-radius: var(--r-btn); }
.notice { margin: 0; }
.coverage { margin: 0 0 8px; }
.drop-overlay {
  position: fixed; inset: 0; display: grid; place-items: center; background: color-mix(in srgb, var(--page) 70%, transparent);
  border: 4px dashed var(--accent); z-index: 50; pointer-events: none;
}
.drop-card { padding: 24px 32px; border-radius: var(--r-card); background: var(--card); color: var(--ink); font: 600 20px/1.3 var(--f-ui); }
@media (max-width: 1000px) { .layout { grid-template-columns: 1fr; } .side { position: static; } }
</style>
