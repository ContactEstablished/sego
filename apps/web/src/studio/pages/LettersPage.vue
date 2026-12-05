<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, toUserError, UserFacingError } from '@shared/api/client'
import type { Chapter, LetterSummary } from '@shared/api/types'
import { useJobs } from '@shared/composables/useJobs'
import { isDesktop, onDesktopDrop, pickFiles } from '@shared/composables/useDesktop'
import { useTerms } from '@shared/terms/useTerms'
import LetterEditor from '../letters/LetterEditor.vue'

const { t } = useTerms()
const route = useRoute()
const router = useRouter()

const letters = ref<LetterSummary[]>([])
const chapters = ref<Chapter[]>([])
const loading = ref(true)
const error = ref<UserFacingError | null>(null)
const dropping = ref(false)
const fileInput = ref<HTMLInputElement | null>(null)
/** While an email we were handed is importing: the jobs that had already finished, so we spot the new one. */
const awaitingEmail = ref<Set<string> | null>(null)

/** Which letter is open: ?open=<id>, or ?open=new. Kept in the URL so Back works. */
const open = computed(() => (typeof route.query.open === 'string' ? route.query.open : null))
const chapterName = computed(() => new Map(chapters.value.map((c) => [c.id, c.name])))
/** The editor keeps its key when a new letter gets its id, so it isn't rebuilt mid-edit. */
const editorKey = ref(open.value)
let createdId: string | null = null
watch(open, (next) => {
  if (!(editorKey.value === 'new' && next === createdId)) editorKey.value = next
})

const { active, jobs, cancel } = useJobs(() => void load())

watch(jobs, (list) => {
  const since = awaitingEmail.value
  if (since === null) return
  const finished = list.filter((j) => j.finishedAt && !since.has(j.id))
  const done = finished.find((j) => j.letterIds.length > 0)
  if (done) {
    awaitingEmail.value = null
    void load()
    show(done.letterIds[0]!)
  } else if (finished[0] && finished[0].problems > 0) {
    awaitingEmail.value = null
    error.value = new UserFacingError(finished[0].problemFiles[0]?.message ?? "That file couldn't be added.", 'Check that it is an email saved as a .eml file.')
  }
}, { deep: true })

async function load() {
  try {
    ;[letters.value, chapters.value] = await Promise.all([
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

function onSaved(letter: { id: string }) {
  void load()
  if (open.value === 'new') {
    createdId = letter.id
    show(letter.id)
  }
}

function show(id: string | null) {
  void router.replace({ query: id ? { open: id } : {} })
}

async function importPaths(paths: string[]) {
  const emails = paths.filter((p) => p.toLowerCase().endsWith('.eml'))
  if (emails.length === 0) {
    if (paths.length) error.value = new UserFacingError('Only saved emails (.eml files) can be dropped here.', 'Photos go in the Inbox.')
    return
  }
  try {
    await api.post('/api/import/paths', { paths: emails })
    awaitingEmail.value = new Set(jobs.value.filter((j) => j.finishedAt).map((j) => j.id))
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function uploadFiles(files: FileList | File[]) {
  const list = [...files].filter((f) => f.name.toLowerCase().endsWith('.eml'))
  if (list.length === 0) {
    error.value = new UserFacingError('Only saved emails (.eml files) can be dropped here.', 'Photos go in the Inbox.')
    return
  }
  const form = new FormData()
  for (const f of list) form.append('files', f, f.name)
  try {
    await api.upload('/api/import/upload', form)
    awaitingEmail.value = new Set(jobs.value.filter((j) => j.finishedAt).map((j) => j.id))
    error.value = null
  } catch (e) {
    error.value = toUserError(e)
  }
}

async function addEmail() {
  if (isDesktop()) await importPaths(await pickFiles('Choose a saved email', ['eml']))
  else fileInput.value?.click()
}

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

let stopDesktopDrop: (() => void) | null = null
onMounted(async () => {
  window.addEventListener('dragover', onDragOver)
  window.addEventListener('dragleave', onDragLeave)
  window.addEventListener('drop', onDrop)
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
  stopDesktopDrop?.()
})

function formatDate(iso: string) {
  return new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, { weekday: 'short', month: 'short', day: 'numeric', year: 'numeric' })
}
</script>

<template>
  <section class="letters" :class="{ dropping }">
    <header class="head">
      <div>
        <h1>{{ t('entries', { capitalize: true }) }}</h1>
        <p class="secondary intro">
          Paste a {{ t('entry') }} into a new one, or drop an email saved as a file (.eml) anywhere on this page.
          Photos attached to the email are added to your library.
        </p>
      </div>
      <div class="head-actions">
        <button type="button" class="btn btn-secondary" @click="addEmail">Add email file…</button>
        <button type="button" class="btn btn-primary" @click="show('new')">New {{ t('entry') }}</button>
        <input ref="fileInput" class="sr-only" type="file" accept=".eml,message/rfc822" multiple tabindex="-1" aria-hidden="true"
               @change="uploadFiles(($event.target as HTMLInputElement).files ?? []); ($event.target as HTMLInputElement).value = ''" />
      </div>
    </header>

    <div v-if="error" class="card problem" role="alert">
      <strong>{{ error.whatHappened }}</strong>
      <span>{{ error.whatToDo }}</span>
    </div>

    <section v-if="active" class="card progress" aria-live="polite">
      <div class="progress-row">
        <strong>Adding {{ active.done }} of {{ active.total }}…</strong>
        <button type="button" class="btn btn-secondary" @click="cancel(active.id)">Stop</button>
      </div>
      <progress :value="active.done" :max="Math.max(active.total, 1)" :aria-label="`Added ${active.done} of ${active.total}`" />
    </section>
    <p v-else-if="awaitingEmail !== null" class="secondary" aria-live="polite">Reading the email…</p>

    <div class="layout" :class="{ editing: open }">
      <nav class="list-col" :aria-label="t('entries', { capitalize: true })">
        <p v-if="loading" class="secondary">Loading…</p>
        <div v-else-if="letters.length === 0" class="card empty">
          <h2>No {{ t('entries') }} yet</h2>
          <p class="secondary">Start one with <strong>New {{ t('entry') }}</strong>, or drop a saved email here.</p>
        </div>
        <ol v-else class="list">
          <li v-for="l in letters" :key="l.id">
            <RouterLink :to="{ query: { open: l.id } }" class="item" :class="{ current: open === l.id }" :aria-current="open === l.id ? 'true' : undefined">
              <span class="meta">Week {{ l.weekNumber }} · {{ formatDate(l.pDayDate) }}</span>
              <strong class="title">{{ l.title }}</strong>
              <span class="excerpt secondary">{{ l.excerpt || 'Empty' }}</span>
              <span class="tags">
                <span v-if="l.effectiveChapterId" class="tag">{{ chapterName.get(l.effectiveChapterId) }}</span>
                <span v-if="l.mediaCount" class="tag">{{ l.mediaCount }} attached</span>
                <span v-if="l.visibility !== 'Family'" class="tag">{{ l.visibility }}</span>
              </span>
            </RouterLink>
          </li>
        </ol>
      </nav>

      <div v-if="open" class="editor-col">
        <LetterEditor :key="editorKey ?? ''" :letter-id="open === 'new' ? null : open" :chapters="chapters"
                      @saved="onSaved"
                      @deleted="() => { show(null); void load() }"
                      @close="show(null)" />
      </div>
    </div>

    <div v-if="dropping" class="drop-overlay" aria-hidden="true">
      <div class="drop-card">Drop the email to add it as a {{ t('entry') }}</div>
    </div>
  </section>
</template>

<style scoped>
.letters { display: grid; gap: 18px; position: relative; }
.head { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; flex-wrap: wrap; }
.head h1 { margin: 0 0 6px; }
.intro { margin: 0; max-width: 70ch; }
.head-actions { display: flex; gap: 10px; flex-wrap: wrap; }
.problem { display: grid; gap: 4px; border-color: var(--accent); }
.progress { display: grid; gap: 10px; }
.progress-row { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
progress { width: 100%; height: 10px; accent-color: var(--accent); }
.layout { display: grid; grid-template-columns: minmax(0, 720px); gap: 24px; align-items: start; }
.layout.editing { grid-template-columns: 320px minmax(0, 1fr); }
.list { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
.item {
  display: grid; gap: 4px; padding: 14px 16px; border: 1.5px solid var(--line); border-radius: var(--r-card);
  background: var(--card); color: var(--ink); text-decoration: none; min-height: 44px;
}
.item:hover { border-color: var(--ink-2); }
.item.current { border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent) inset; }
.item:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.meta { font: 600 13px/1.3 var(--f-ui); color: var(--ink-2); text-transform: uppercase; letter-spacing: .04em; }
.title { font: 600 17px/1.3 var(--f-ui); }
.excerpt { font-size: 14px; display: -webkit-box; -webkit-line-clamp: 2; line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
.tags { display: flex; gap: 6px; flex-wrap: wrap; }
.tag { padding: 2px 8px; border-radius: 999px; background: var(--tint); color: var(--on-tint); font: 600 12px/1.5 var(--f-ui); }
.empty { display: grid; gap: 6px; }
.empty h2, .empty p { margin: 0; }
.editing .list-col { position: sticky; top: 16px; max-height: calc(100vh - 32px); overflow: auto; }
.drop-overlay {
  position: fixed; inset: 0; display: grid; place-items: center; background: color-mix(in srgb, var(--page) 70%, transparent);
  border: 4px dashed var(--accent); z-index: 50; pointer-events: none;
}
.drop-card { padding: 24px 32px; border-radius: var(--r-card); background: var(--card); color: var(--ink); font: 600 20px/1.3 var(--f-ui); }
@media (max-width: 1100px) {
  .layout.editing { grid-template-columns: 1fr; }
  .editing .list-col { position: static; max-height: none; }
}
</style>
