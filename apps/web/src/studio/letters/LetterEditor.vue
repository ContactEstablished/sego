<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { api, toUserError, type UserFacingError } from '@shared/api/client'
import type { Chapter, Letter, LetterInput, LetterMedia, MediaItem, Visibility, WeekInfo } from '@shared/api/types'
import { insertMediaToken, mediaIdOf, renderLetter } from '@shared/letters/renderLetter'
import { useTerms } from '@shared/terms/useTerms'
import MediaPicker from '../components/MediaPicker.vue'
import VisibilityPicker from '../components/VisibilityPicker.vue'

const props = defineProps<{ letterId: string | null; chapters: Chapter[] }>()
const emit = defineEmits<{ saved: [letter: Letter]; deleted: []; close: [] }>()

const { t } = useTerms()

const draft = reactive({
  title: '',
  pDayDate: '',
  weekNumber: null as number | null,
  chapterId: null as string | null,
  bodyMarkdown: '',
  visibility: 'Family' as Visibility,
})
const media = ref<LetterMedia[]>([])
const hallmarks = ref<Letter['hallmarks']>([])
const sourcePath = ref<string | null>(null)
const week = ref<WeekInfo | null>(null)
const loading = ref(true)
const saving = ref(false)
const error = ref<UserFacingError | null>(null)
const status = ref('')
const preview = ref(false)
const pickerOpen = ref(false)
const inserting = ref(false)
const confirmDelete = ref(false)
const body = ref<HTMLTextAreaElement | null>(null)

/** Becomes the new id after the first save, so later saves update the same letter. */
const currentId = ref<string | null>(props.letterId)
const isNew = computed(() => currentId.value === null)
const inlineIds = computed(() => new Set(
  [...draft.bodyMarkdown.matchAll(/\]\((media:[^)\s]+)\)/g)].map((m) => mediaIdOf(m[1])).filter((x): x is string => !!x),
))
const photos = computed(() => media.value.filter((m) => m.media.kind === 'Photo'))
const previewHtml = computed(() => renderLetter(draft.bodyMarkdown, {
  mediaUrl: (id) => `/api/media/${id}/web`,
  caption: (id) => media.value.find((m) => m.mediaId === id)?.media.caption ?? null,
}))
const automaticLabel = computed(() =>
  week.value?.chapterName ? `Automatic: ${week.value.chapterName}` : `Automatic (no ${t('chapter')} covers this date yet)`)

function fill(letter: Letter) {
  Object.assign(draft, {
    title: letter.title, pDayDate: letter.pDayDate, weekNumber: letter.weekNumber, chapterId: letter.chapterId,
    bodyMarkdown: letter.bodyMarkdown, visibility: letter.visibility,
  })
  media.value = letter.media
  hallmarks.value = letter.hallmarks
  sourcePath.value = letter.sourceRelativePath
}

async function loadWeek(date?: string) {
  week.value = await api.get<WeekInfo>(`/api/letters/week${date ? `?date=${date}` : ''}`)
}

async function onDateChange() {
  if (!draft.pDayDate) return
  try {
    await loadWeek(draft.pDayDate)
    draft.weekNumber = week.value!.weekNumber
  } catch (e) {
    error.value = toUserError(e)
  }
}

onMounted(async () => {
  try {
    if (props.letterId) {
      const letter = await api.get<Letter>(`/api/letters/${props.letterId}`)
      fill(letter)
      await loadWeek(letter.pDayDate)
    } else {
      await loadWeek()
      draft.pDayDate = week.value!.date
      draft.weekNumber = week.value!.weekNumber
    }
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    loading.value = false
  }
})

function move(index: number, by: number) {
  const list = [...media.value]
  const [item] = list.splice(index, 1)
  list.splice(index + by, 0, item!)
  media.value = list
}

function remove(id: string) {
  media.value = media.value.filter((m) => m.mediaId !== id)
}

async function addFromLibrary(ids: string[]) {
  if (ids.length === 0) return
  try {
    const all = await api.get<MediaItem[]>('/api/media')
    const byId = new Map(all.map((m) => [m.id, m]))
    for (const id of ids) {
      const item = byId.get(id)
      if (item && !media.value.some((m) => m.mediaId === id)) media.value.push({ mediaId: id, role: 'Gallery', media: item })
    }
  } catch (e) {
    error.value = toUserError(e)
  }
}

function insertPhoto(m: LetterMedia) {
  const el = body.value
  const cursor = el ? el.selectionStart : draft.bodyMarkdown.length
  const r = insertMediaToken(draft.bodyMarkdown, cursor, m.mediaId, m.media.caption ?? '')
  draft.bodyMarkdown = r.text
  inserting.value = false
  requestAnimationFrame(() => {
    el?.focus()
    el?.setSelectionRange(r.cursor, r.cursor)
  })
}

async function save() {
  saving.value = true
  status.value = ''
  const input: LetterInput = {
    title: draft.title.trim() || null,
    pDayDate: draft.pDayDate,
    weekNumber: draft.weekNumber,
    chapterId: draft.chapterId,
    bodyMarkdown: draft.bodyMarkdown,
    visibility: draft.visibility,
    media: media.value.map((m) => m.mediaId),
  }
  try {
    const saved = currentId.value
      ? await api.put<Letter>(`/api/letters/${currentId.value}`, input)
      : await api.post<Letter>('/api/letters', input)
    fill(saved)
    currentId.value = saved.id
    error.value = null
    status.value = 'Saved.'
    emit('saved', saved)
  } catch (e) {
    error.value = toUserError(e)
  } finally {
    saving.value = false
  }
}

async function destroy() {
  if (!currentId.value) return
  try {
    await api.del(`/api/letters/${currentId.value}`)
    emit('deleted')
  } catch (e) {
    error.value = toUserError(e)
  }
}

function formatDate(iso: string) {
  return new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, { dateStyle: 'medium' })
}
</script>

<template>
  <form class="card editor" :aria-label="isNew ? `New ${t('entry')}` : `Edit ${draft.title}`" @submit.prevent="save">
    <header class="editor-head">
      <h2>{{ isNew ? `New ${t('entry')}` : draft.title || `Week ${draft.weekNumber}` }}</h2>
      <button type="button" class="btn btn-secondary" @click="emit('close')">Close</button>
    </header>

    <p v-if="loading" class="secondary">Loading…</p>
    <template v-else>
      <div v-if="error" class="problem" role="alert">
        <strong>{{ error.whatHappened }}</strong> <span>{{ error.whatToDo }}</span>
      </div>

      <div class="field">
        <label for="l-title">Title</label>
        <input id="l-title" v-model="draft.title" class="input" maxlength="300" :placeholder="`Week ${draft.weekNumber ?? ''}`" />
      </div>

      <div class="row">
        <div class="field">
          <label for="l-date">{{ t('entryDay', { capitalize: true }) }} date</label>
          <input id="l-date" v-model="draft.pDayDate" type="date" class="input" required @change="onDateChange" />
        </div>
        <div class="field narrow">
          <label for="l-week">Week</label>
          <input id="l-week" v-model.number="draft.weekNumber" type="number" class="input" min="-520" max="1040" />
        </div>
        <div class="field grow">
          <label for="l-chapter">{{ t('chapter', { capitalize: true }) }}</label>
          <select id="l-chapter" v-model="draft.chapterId" class="input">
            <option :value="null">{{ automaticLabel }}</option>
            <option v-for="c in chapters" :key="c.id" :value="c.id">{{ c.name }}</option>
          </select>
        </div>
      </div>

      <VisibilityPicker v-model="draft.visibility" :legend="`Who can read this ${t('entry')}`" />

      <div class="field">
        <div class="body-head">
          <label for="l-body">{{ preview ? 'Preview' : `The ${t('entry')}` }}</label>
          <div class="body-tools">
            <button v-if="!preview" type="button" class="btn btn-secondary" :aria-expanded="inserting" :disabled="photos.length === 0"
                    :title="photos.length === 0 ? 'Attach photos first' : ''" @click="inserting = !inserting">
              Insert photo here
            </button>
            <button type="button" class="btn btn-secondary" :aria-pressed="preview" @click="preview = !preview">
              {{ preview ? 'Back to editing' : 'Preview' }}
            </button>
          </div>
        </div>
        <div v-if="inserting && !preview" class="insert" role="group" aria-label="Choose a photo to place in the text">
          <button v-for="m in photos" :key="m.mediaId" type="button" class="insert-tile" :aria-label="`Insert ${m.media.caption || m.media.originalFileName}`"
                  @click="insertPhoto(m)">
            <img :src="`/api/media/${m.mediaId}/thumb`" alt="" />
          </button>
        </div>
        <textarea v-show="!preview" id="l-body" ref="body" v-model="draft.bodyMarkdown" class="input body" rows="16"
                  :placeholder="`Paste or type the ${t('entry')} here.`" />
        <!-- renderLetter has raw HTML off and only emits library images, so v-html is safe here. -->
        <div v-if="preview" class="letter-body preview" v-html="previewHtml" />
        <span v-if="!preview" class="hint">A blank line starts a new paragraph. Photos placed in the text show where you put them.</span>
      </div>

      <section class="attached" aria-labelledby="att-h">
        <div class="body-head">
          <h3 id="att-h">Photos and recordings ({{ media.length }})</h3>
          <button type="button" class="btn btn-secondary" @click="pickerOpen = true">Add from library…</button>
        </div>
        <p v-if="media.length === 0" class="secondary">None yet.</p>
        <ol class="att-list">
          <li v-for="(m, i) in media" :key="m.mediaId" class="att">
            <img v-if="m.media.hasPreview" :src="`/api/media/${m.mediaId}/thumb`" alt="" class="att-thumb" />
            <span v-else class="att-thumb ph">{{ m.media.kind }}</span>
            <span class="att-name">
              {{ m.media.caption || m.media.originalFileName }}
              <span v-if="inlineIds.has(m.mediaId)" class="tag">in the text</span>
              <span v-if="m.media.visibility !== 'Family'" class="tag">{{ m.media.visibility }}</span>
            </span>
            <span class="att-actions">
              <button type="button" class="icon-btn" :disabled="i === 0" :aria-label="`Move ${m.media.originalFileName} earlier`" @click="move(i, -1)">↑</button>
              <button type="button" class="icon-btn" :disabled="i === media.length - 1" :aria-label="`Move ${m.media.originalFileName} later`" @click="move(i, 1)">↓</button>
              <button type="button" class="icon-btn" :aria-label="`Remove ${m.media.originalFileName}`" @click="remove(m.mediaId)">✕</button>
            </span>
          </li>
        </ol>
      </section>

      <p v-if="hallmarks.length" class="secondary">
        Linked {{ t('hallmarks') }}:
        <RouterLink v-for="h in hallmarks" :key="h.id" to="/hallmarks" class="hl">{{ h.title }} ({{ formatDate(h.date) }})</RouterLink>
      </p>
      <p v-if="sourcePath" class="secondary small">From the email saved at <span class="mono">{{ sourcePath }}</span></p>

      <div class="actions">
        <button type="submit" class="btn btn-primary" :disabled="saving">{{ saving ? 'Saving…' : 'Save' }}</button>
        <span v-if="status" class="secondary" role="status">{{ status }}</span>
        <span class="spacer" />
        <template v-if="!isNew">
          <button v-if="!confirmDelete" type="button" class="btn btn-secondary" @click="confirmDelete = true">Delete</button>
          <button v-else type="button" class="btn btn-primary" @click="destroy">Yes, delete this {{ t('entry') }}</button>
        </template>
      </div>
      <p v-if="confirmDelete" class="secondary small">The photos stay in your library.</p>
    </template>

    <MediaPicker :open="pickerOpen" title="Add photos from the library" :exclude="media.map((m) => m.mediaId)"
                 :focus-week="draft.weekNumber" @close="pickerOpen = false" @pick="addFromLibrary" />
  </form>
</template>

<style scoped>
.editor { display: grid; gap: 16px; }
.editor-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
.editor-head h2 { margin: 0; font: 600 22px/1.25 var(--f-ui); }
.problem { display: grid; gap: 4px; }
.row { display: flex; gap: 12px; flex-wrap: wrap; }
.grow { flex: 1 1 220px; }
.narrow { width: 110px; }
.body-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
.body-head h3 { margin: 0; font: 600 16px/1.3 var(--f-ui); }
.body-tools { display: flex; gap: 8px; }
.body { font: 400 17px/1.6 var(--f-body, var(--f-ui)); min-height: 320px; resize: vertical; }
.preview { min-height: 320px; padding: 18px 22px; border: 1px solid var(--line); border-radius: var(--r-card); background: var(--page); }
.insert { display: flex; gap: 8px; flex-wrap: wrap; padding: 8px; border: 1px dashed var(--line); border-radius: var(--r-btn); }
.insert-tile { width: 72px; height: 72px; padding: 0; border: 2px solid transparent; border-radius: var(--r-photo); overflow: hidden; cursor: pointer; background: var(--tint); }
.insert-tile:focus-visible, .insert-tile:hover { border-color: var(--accent); }
.insert-tile img { width: 100%; height: 100%; object-fit: cover; }
.attached { display: grid; gap: 10px; }
.att-list { list-style: none; margin: 0; padding: 0; display: grid; gap: 6px; }
.att { display: grid; grid-template-columns: 56px 1fr auto; align-items: center; gap: 12px; }
.att-thumb { width: 56px; height: 56px; object-fit: cover; border-radius: var(--r-photo); background: var(--tint); }
.ph { display: grid; place-items: center; font: 600 12px/1 var(--f-ui); color: var(--ink-2); }
.att-name { font: 500 15px/1.35 var(--f-ui); word-break: break-word; }
.tag { display: inline-block; margin-left: 6px; padding: 2px 8px; border-radius: 999px; background: var(--tint); color: var(--on-tint); font: 600 12px/1.4 var(--f-ui); }
.att-actions { display: flex; gap: 4px; }
.icon-btn {
  width: 44px; height: 44px; border: 1.5px solid var(--line); border-radius: var(--r-btn); background: transparent;
  color: var(--ink); font: 600 16px/1 var(--f-ui); cursor: pointer;
}
.icon-btn:disabled { opacity: .35; cursor: default; }
.icon-btn:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
.hl { margin-left: 6px; }
.small { font-size: 14px; }
.mono { font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; word-break: break-all; }
.actions { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
.spacer { flex: 1; }
</style>
